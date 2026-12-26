using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace DummyClient;

internal enum RunScenario { Load, Rewards }

internal sealed record RunOptions(int Clients, int Concurrency, int PreparationConcurrency,
    int TimeoutSeconds, string MySqlPath, string RedisPath, string Output, string RepositoryRoot, RunScenario Scenario)
{
    public static RunOptions Parse(string[] args)
    {
        var root = Directory.GetCurrentDirectory();
        while (!File.Exists(Path.Combine(root, "zombie_survival-3Dgame_Server.sln")))
            root = Directory.GetParent(root)?.FullName ?? throw new ArgumentException("저장소 내부에서 실행하세요.");
        var values = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length || !new[] { "--clients", "--concurrency", "--prepare-concurrency",
                    "--timeout", "--mysql", "--redis", "--output", "--scenario" }.Contains(args[i]) || !values.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("옵션: --scenario load|rewards --clients --concurrency --prepare-concurrency --timeout --mysql --redis --output (각각 값 필요)");
        }
        int Number(string name, int fallback, int max)
        {
            var value = values.TryGetValue(name, out var text) ? int.Parse(text, CultureInfo.InvariantCulture) : fallback;
            return value > 0 && value <= max ? value : throw new ArgumentException($"{name}: 1~{max} 필요");
        }
        var scenario = values.GetValueOrDefault("--scenario", "load") switch
        {
            "load" => RunScenario.Load,
            "rewards" => RunScenario.Rewards,
            _ => throw new ArgumentException("--scenario: load 또는 rewards 필요")
        };
        var clients = Number("--clients", scenario == RunScenario.Rewards ? 10 : 10_000,
            scenario == RunScenario.Rewards ? 100 : 10_000);
        if (scenario == RunScenario.Rewards && clients < 2)
            throw new ArgumentException("보상 검증은 사용자 격리 확인을 위해 --clients 2 이상이 필요합니다.");
        var extractedRedis = Path.Combine(root, "DummyClient", "temp-build", "redis-tool", "extracted");
        var defaultRedis = Directory.Exists(extractedRedis)
            ? "wsl:Ubuntu:" + LocalRedis.ToLinuxPath(Path.Combine(extractedRedis, "usr", "bin", "redis-server"))
            : @"C:\Program Files\Redis\redis-server.exe";
        return new RunOptions(clients, Number("--concurrency", scenario == RunScenario.Rewards ? Math.Min(4, clients) : clients, clients),
            Number("--prepare-concurrency", Math.Min(32, clients), clients), Number("--timeout", 120, 600),
            values.GetValueOrDefault("--mysql", @"C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqld.exe"),
            values.GetValueOrDefault("--redis", defaultRedis),
            Path.GetFullPath(values.GetValueOrDefault("--output", Path.Combine(root,
                scenario == RunScenario.Rewards ? "RewardClientResult.md" : "DummyClientResult.md"))), root, scenario);
    }
}

internal sealed class RunResult(RunOptions options)
{
    public RunOptions Options { get; } = options;
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
    public DateTimeOffset FinishedAt { get; set; }
    public RunMetrics Preparation { get; } = new();
    public RunMetrics Load { get; } = new();
    public RunMetrics Probes { get; } = new();
    public List<string> Checks { get; } = new();
    public Dictionary<string, long> DatabaseChecks { get; } = new();
    public Dictionary<string, long> DatabaseExpected { get; } = new();
    public List<VerificationResult> Verifications { get; } = new();
    public int AuxiliaryAccounts { get; set; }
    public ServerLog ServerLog { get; } = new();
    public ResourceMonitor? Resources { get; set; }
    public string DatabaseVersion { get; set; } = "미실행";
    public string RedisVersion { get; set; } = "미실행";
    public string Address { get; set; } = "미실행";
    public string? Failure { get; set; }
    public string? CleanupFailure { get; set; }
    public bool Cancelled { get; set; }
}

internal static class DummyClientRun
{
    public static async Task<int> ExecuteAsync(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        RunOptions options;
        try { options = RunOptions.Parse(args); }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
        var result = new RunResult(options);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        ConsoleCancelEventHandler cancelHandler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancelHandler;
        var runId = Guid.NewGuid().ToString("N");
        var mailbox = new TestMailbox();
        var database = new LocalMySql(options.RepositoryRoot, runId);
        var redis = new LocalRedis(options.RepositoryRoot, runId);
        LocalTestHost? host = null;
        var environment = new Dictionary<string, string?>();
        try
        {
            Console.WriteLine("격리 MySQL 초기화 중...");
            await database.StartAsync(options.MySqlPath, cancellation.Token);
            result.DatabaseVersion = database.Version;
            await redis.StartAsync(options.RedisPath, cancellation.Token);
            result.RedisVersion = redis.Version;
            void Configure(string key, string value)
            {
                environment[key] = Environment.GetEnvironmentVariable(key);
                Environment.SetEnvironmentVariable(key, value);
            }
            Configure("ConnectionStrings__DefaultConnection", database.DatabaseConnection);
            Configure("Jwt__SecretKey", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            Configure("Jwt__ExpirationMinutes", "1440");
            Configure("PlayerDefaultData__InitialGold", "10000");
            Configure("PlayerDefaultData__RepairGoldWhenZero", "false");
            Configure("SmtpEmail__Host", "mailbox.invalid");
            Configure("SmtpEmail__FromAddress", "dummy@example.invalid");
            Configure("SmtpEmail__UserName", "");
            Configure("RedisSession__Connection", redis.RedisConnection);
            Configure("RedisSession__AlertWebhookUrl", "");
            if (options.Scenario == RunScenario.Rewards)
            {
                Configure("Observability__Enabled", "false");
                Configure("RedisSession__EndedTtlSeconds", "30");
                Configure("RedisSession__RetentionDays", "3");
                Configure("RedisSession__TimeToleranceSeconds", "5");
            }
            host = new LocalTestHost(Path.Combine(options.RepositoryRoot, "zombie_servival-3Dgame_Server"), mailbox, result.ServerLog);
            host.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
            host.StartServer();
            var addresses = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()
                ?? throw new InvalidOperationException("Kestrel 수신 주소가 없습니다.");
            using var client = new HttpClient(new SocketsHttpHandler
                { UseProxy = false, AllowAutoRedirect = false, UseCookies = false,
                    MaxConnectionsPerServer = options.Scenario == RunScenario.Rewards ? Math.Max(4, options.Concurrency) : options.Concurrency })
            {
                BaseAddress = new Uri(addresses.Addresses.Single()),
                Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
            };
            result.Address = client.BaseAddress?.ToString() ?? "unknown";
            var probes = new ApiTransport(client, result.Probes);
            await probes.SendAsync<bool>("Health.Before", HttpMethod.Get, "health", null, null, cancellation.Token);
            result.Checks.Add("실행 전 /health 200");

            if (options.Scenario == RunScenario.Rewards)
            {
                await RewardVerification.ExecuteAsync(client, mailbox, database, redis, result, runId, cancellation.Token);
            }
            else
            {
                var prefix = "d" + runId[..8];
                var smoke = new ClientScenario(probes, mailbox);
                var smokeAccount = await smoke.Auth.RegisterAsync(prefix + "warm", GenerateCredential(), cancellation.Token);
                await smoke.ExecuteAsync(smokeAccount, cancellation.Token);
                await probes.SendAsync<bool>("Probe.Unauthorized", HttpMethod.Get, "api/player-data/me", null, null, cancellation.Token, 401);
                await probes.SendAsync<bool>("Probe.InvalidLogin", HttpMethod.Post, "api/auth/login",
                    new Dictionary<string, string> { ["userName"] = prefix + "missing", ["password"] = GenerateCredential() },
                    null, cancellation.Token, 401);
                await probes.SendAsync<bool>("Probe.InvalidStat", HttpMethod.Post, "api/player/stats/upgrades",
                    new { statName = "invalid" }, smokeAccount.Token, cancellation.Token, 400);
                result.Checks.Add("스모크: 4개 도메인 정상 흐름 및 비인증 401·잘못된 로그인 401·잘못된 스탯 400 확인");

                var accounts = new ConcurrentBag<Account>();
                var prepare = new ClientScenario(new ApiTransport(client, result.Preparation), mailbox);
                await RunPhaseAsync("계정 준비", Enumerable.Range(0, options.Clients), options.PreparationConcurrency,
                    result.Preparation, async (index, ct) =>
                    {
                        var account = await prepare.Auth.RegisterAsync(prefix + "c" + index, GenerateCredential(), ct);
                        accounts.Add(account);
                    }, cancellation.Token);

                var scenario = new ClientScenario(new ApiTransport(client, result.Load), mailbox);
                result.Resources = new ResourceMonitor(database.Process);
                using (var monitoring = new CancellationTokenSource())
                {
                    var sampling = result.Resources.RunAsync(monitoring.Token);
                    try
                    {
                        await RunPhaseAsync("본 부하", accounts, options.Concurrency, result.Load,
                            scenario.ExecuteAsync, cancellation.Token);
                    }
                    finally { await monitoring.CancelAsync(); await sampling; }
                }
                // Let responses that reached the server after client timeouts finish before persistence checks.
                await probes.SendAsync<bool>("Live.After", HttpMethod.Get, "live", null, null, cancellation.Token);
                await probes.SendAsync<bool>("Health.After", HttpMethod.Get, "health", null, null, cancellation.Token);
                result.Checks.Add("실행 후 /live·/health 200");
                await CheckDatabaseAsync(database.DatabaseConnection, prefix, result, cancellation.Token);
                if (result.Preparation.Completed != options.Clients || result.Load.Completed != options.Clients)
                    result.Failure = "일부 클라이언트가 준비 또는 전체 시나리오를 완료하지 못했습니다.";
            }
        }
        catch (OperationCanceledException)
        {
            result.Cancelled = true;
            result.Failure = "취소 또는 전체 실행 제한 시간(30분) 초과. 완료된 요청만 집계했습니다.";
        }
        catch (Exception ex)
        {
            // Credentials and tokens must never be written to the report.
            result.Failure = ex is ApiFailure or InvariantFailure
                ? $"실행 중단: {ex.GetType().Name}: {ex.Message}"
                : $"실행 중단: {ex.GetType().Name}";
            Console.Error.WriteLine($"실행 중단: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (host is not null)
            {
                try { await host.DisposeAsync(); }
                catch (Exception ex) { result.CleanupFailure = "호스트 정리: " + ex.GetType().Name; }
            }
            foreach (var (key, value) in environment) Environment.SetEnvironmentVariable(key, value);
            try { await database.DisposeAsync(); }
            catch (Exception ex) { result.CleanupFailure = "MySQL 정리: " + ex.GetType().Name; }
            try { await redis.DisposeAsync(); }
            catch (Exception ex) { result.CleanupFailure = "Redis 정리: " + ex.GetType().Name; }
            result.FinishedAt = DateTimeOffset.Now;
            await ResultWriter.WriteAsync(result);
            Console.CancelKeyPress -= cancelHandler;
            Console.WriteLine($"결과 저장: {options.Output}");
        }
        return result.Failure is null && result.CleanupFailure is null ? 0 : 1;
    }

    internal static string GenerateCredential() => "Dummy" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) + "!";

    internal static async Task RunPhaseAsync<T>(string label, IEnumerable<T> items, int concurrency,
        RunMetrics metrics, Func<T, CancellationToken, Task> action, CancellationToken ct)
    {
        Console.WriteLine($"{label}: 최대 동시 클라이언트 {concurrency:N0}");
        var watch = Stopwatch.StartNew();
        using var progressCancellation = new CancellationTokenSource();
        var progress = PrintProgressAsync(label, metrics, progressCancellation.Token);
        try
        {
            await Parallel.ForEachAsync(items, new ParallelOptions
                { MaxDegreeOfParallelism = concurrency, CancellationToken = ct }, async (item, token) =>
            {
                metrics.StartClient();
                Exception? failure = null;
                try { await action(item, token); }
                catch (Exception ex) { failure = ex; }
                finally { metrics.FinishClient(failure); }
            });
        }
        finally
        {
            metrics.Elapsed = watch.Elapsed;
            await progressCancellation.CancelAsync();
            await progress;
            Console.WriteLine($"{label} 종료: 성공 {metrics.Completed:N0}, 실패 {metrics.Failed:N0}, {watch.Elapsed.TotalSeconds:F1}s");
        }
    }

    private static async Task PrintProgressAsync(string label, RunMetrics metrics, CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await Task.Delay(5000, ct);
                Console.WriteLine($"{label}: 시작 {metrics.Started:N0}, 성공 {metrics.Completed:N0}, 실패 {metrics.Failed:N0}, 진행 {metrics.Active:N0}, 요청 {metrics.RequestCount:N0}");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private static async Task CheckDatabaseAsync(string connectionString, string prefix, RunResult result, CancellationToken ct)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(ct);
        foreach (var (label, sql) in new Dictionary<string, string>
        {
            ["더미 계정 수"] = "SELECT COUNT(*) FROM Users WHERE UserName LIKE @prefix",
            ["골드 9750 저장 수"] = "SELECT COUNT(*) FROM PlayerSaveData s JOIN Users u ON u.Id=s.PlayerId WHERE u.UserName LIKE @prefix AND s.Gold=9750",
            ["공격력 강화 레벨 2 저장 수"] = "SELECT COUNT(*) FROM PlayerStatUpgradeStates t JOIN PlayerSaveData s ON s.Id=t.PlayerSaveDataId JOIN Users u ON u.Id=s.PlayerId WHERE u.UserName LIKE @prefix AND t.StatName='AttackPower' AND t.UpgradeLevel=2",
            ["보유 무기 2개 저장 수"] = "SELECT COUNT(*) FROM (SELECT s.Id FROM PlayerSaveData s JOIN Users u ON u.Id=s.PlayerId JOIN PlayerWeaponStates w ON w.PlayerSaveDataId=s.Id WHERE u.UserName LIKE @prefix AND w.IsOwned=1 GROUP BY s.Id HAVING COUNT(*)=2) counted",
            ["음수 골드 수"] = "SELECT COUNT(*) FROM PlayerSaveData WHERE Gold<0"
        })
        {
            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@prefix", prefix + "c%");
            result.DatabaseChecks[label] = Convert.ToInt64(await command.ExecuteScalarAsync(ct));
        }
        if (result.DatabaseChecks["골드 9750 저장 수"] != result.Options.Clients
            || result.DatabaseChecks["공격력 강화 레벨 2 저장 수"] != result.Options.Clients
            || result.DatabaseChecks["보유 무기 2개 저장 수"] != result.Options.Clients
            || result.DatabaseChecks["음수 골드 수"] != 0)
            result.Failure = "DB 최종 저장 상태가 전체 클라이언트 기대값과 다릅니다.";
    }
}
