using System.Collections.Concurrent;
using MySqlConnector;
using StackExchange.Redis;
using zombie_survival_3Dgame_Server.Contracts.GameSession;
using zombie_survival_3Dgame_Server.Contracts.Reward;

namespace DummyClient;

internal sealed record VerificationResult(string Name, bool Passed, string Detail);

internal sealed class RewardVerification(HttpClient client, TestMailbox mailbox, LocalMySql database,
    LocalRedis redis, RunResult result, string runId)
{
    private readonly ApiTransport probes = new(client, result.Probes);
    private readonly ConcurrentDictionary<string, int> expectedGold = new();
    private readonly ConcurrentDictionary<string, int> awardedSessions = new();
    private readonly ConcurrentDictionary<string, GameSessionResponse> paidSessions = new();
    private readonly string prefix = "r" + runId[..8];
    private int auxiliary;
    private bool redisStopped;

    public static Task ExecuteAsync(HttpClient client, TestMailbox mailbox, LocalMySql database,
        LocalRedis redis, RunResult result, string runId, CancellationToken ct) =>
        new RewardVerification(client, mailbox, database, redis, result, runId).RunAsync(ct);

    private async Task RunAsync(CancellationToken ct)
    {
        // Connect only to the disposable instance created by this runner.
        using var redisClient = await ConnectionMultiplexer.ConnectAsync(redis.RedisConnection).WaitAsync(ct);
        var cache = redisClient.GetDatabase();
        var accounts = new ConcurrentBag<Account>();
        var preparationApi = new ApiTransport(client, result.Preparation);
        var auth = new AuthClient(preparationApi, mailbox);
        var initialInventory = new InventoryClient(preparationApi);
        await DummyClientRun.RunPhaseAsync("보상 계정 준비", Enumerable.Range(0, result.Options.Clients),
            result.Options.PreparationConcurrency, result.Preparation, async (index, token) =>
            {
                var account = await auth.RegisterAsync(prefix + "c" + index, DummyClientRun.GenerateCredential(), token);
                Check((await initialInventory.GetAsync(account, token)).Gold == 10_000, "정상 흐름의 초기 인벤토리 골드");
                expectedGold[account.UserId] = 10_000;
                accounts.Add(account);
            }, ct);
        Check(result.Preparation.Completed == result.Options.Clients, "보상 검증 계정 준비 완료");
        var prepared = accounts.ToArray();
        var api = new RewardClients(probes);

        await VerifyAsync("정상 지급·시작 재시도·변경된 중복 청구·Redis 종료 TTL", async () =>
        {
            var normalApi = new ApiTransport(client, result.Load);
            var normal = new RewardClients(normalApi);
            result.Resources = new ResourceMonitor(database.Process);
            using var monitoring = new CancellationTokenSource();
            var sampling = result.Resources.RunAsync(monitoring.Token);
            try
            {
                await DummyClientRun.RunPhaseAsync("보상 정상 흐름", prepared, result.Options.Concurrency,
                    result.Load, async (account, token) =>
                    {
                        var session = await normal.StartAsync(account, token);
                        Check((await normal.StartAsync(account, token)).SessionId == session.SessionId, "시작 재시도는 같은 세션 반환");
                        await normal.WaveAsync(account, session, 1, 5, token);
                        await normal.WaveAsync(account, session, 2, 10, token);
                        var paid = await normal.ClaimAsync(account, RewardClients.Request(session, 2), token);
                        TrackPayment(account, paid);
                        var replay = await normal.ClaimAsync(account, new RewardRequest
                        { SessionId = session.SessionId, SurvivalTime = 999_999, ClearWave = 99, KillZombies = 999 }, token);
                        Check(replay.AlreadyClaimed && replay.AwardedGold == paid.AwardedGold
                            && replay.CurrentGold == paid.CurrentGold,
                            "변경된 중복 청구는 원래 지급 결과 반환");
                        Check(replay.ClaimedAtUtc == paid.ClaimedAtUtc, "최초 지급과 재청구의 수령 시각 일치");
                        var saved = await normal.GetAsync(account, session.SessionId, token);
                        Check(saved.CompletedAtUtc.HasValue && saved.ClaimedAtUtc.HasValue && saved.ClearWave == 2
                            && saved.KillZombies == 10 && saved.AwardedGold == paid.AwardedGold, "최종 결과 동결");
                        paidSessions[account.UserId] = saved;
                        var login = await new AuthClient(normalApi, mailbox).LoginAsync(account.UserName, account.Credential, token);
                        var inventory = await new InventoryClient(normalApi).GetAsync(account with { Token = login.AccessToken }, token);
                        Check(inventory.Gold == paid.CurrentGold, "재로그인 후 인벤토리에 보상 골드 유지");
                        var ttl = await cache.KeyTimeToLiveAsync(Key(account, session)).WaitAsync(token);
                        Check(ttl.HasValue && ttl.Value > TimeSpan.Zero && ttl.Value <= TimeSpan.FromSeconds(30),
                            "SQL 완료 뒤 Redis TTL은 30초 이하");
                    }, ct);
            }
            finally { await monitoring.CancelAsync(); await sampling; }
            Check(result.Load.Completed == result.Options.Clients, "전체 계정 정상 지급 흐름 완료");
        }, ct);

        await VerifyAsync("비인증 보상·세션 요청 401", async () =>
        {
            var body = new RewardRequest { SessionId = new string('a', 32), SurvivalTime = 0, ClearWave = 0, KillZombies = 0 };
            await probes.SendAsync<bool>("Probe.Reward.Unauthorized", HttpMethod.Post, "api/rewards/survival", body, null, ct, 401);
            await probes.SendAsync<bool>("Probe.Session.Unauthorized", HttpMethod.Post, "api/game-sessions", null, null, ct, 401);
        }, ct);

        await VerifyAsync("존재하지 않는 세션 청구 404", async () =>
        {
            await RejectClaimAsync(prepared[0], new RewardRequest
            { SessionId = Guid.NewGuid().ToString("N"), SurvivalTime = 0, ClearWave = 0, KillZombies = 0 }, 404, ct);
        }, ct);

        await VerifyAsync("다른 계정의 세션 조회·웨이브·보상 404", async () =>
        {
            var owner = await NewAccountAsync(ct);
            var session = await api.StartAsync(owner, ct);
            var other = prepared[0];
            await probes.SendAsync<bool>("Probe.Session.OtherOwner", HttpMethod.Get,
                $"api/game-sessions/{session.SessionId}", null, other.Token, ct, 404);
            await RejectWaveAsync(other, session, 1, 10, 404, ct);
            await RejectClaimAsync(other, RewardClients.Request(session), 404, ct);
            await AssertUnpaidAsync(owner, session, true, ct);
        }, ct);

        await VerifyAsync("조작 시간·음수 입력 400 및 지급 없음", async () =>
        {
            var account = await NewAccountAsync(ct);
            var session = await api.StartAsync(account, ct);
            await RejectClaimAsync(account, new RewardRequest
            { SessionId = session.SessionId, SurvivalTime = RewardClients.Elapsed(session) + 3600, ClearWave = 0, KillZombies = 0 }, 400, ct);
            await RejectClaimAsync(account, new RewardRequest
            { SessionId = session.SessionId, SurvivalTime = -1, ClearWave = 0, KillZombies = 0 }, 400, ct);
            await RejectClaimAsync(account, new RewardRequest
            { SessionId = session.SessionId, SurvivalTime = RewardClients.Elapsed(session), ClearWave = 0, KillZombies = -1 }, 400, ct);
            await AssertUnpaidAsync(account, session, true, ct);
        }, ct);

        await VerifyAsync("웨이브 건너뛰기·중복·처치 감소·미기록 종료 409", async () =>
        {
            var account = await NewAccountAsync(ct);
            var session = await api.StartAsync(account, ct);
            await api.WaveAsync(account, session, 1, 10, ct);
            await RejectWaveAsync(account, session, 3, 20, 409, ct);
            await RejectWaveAsync(account, session, 1, 10, 409, ct);
            await RejectWaveAsync(account, session, 2, 9, 409, ct);
            await RejectClaimAsync(account, RewardClients.Request(session, 2), 409, ct);
            var progress = await api.GetAsync(account, session.SessionId, ct);
            Check(progress.ClearWave == 1 && progress.KillZombies == 10, "거절된 보고가 Redis 진행을 변경하지 않음");
            await AssertUnpaidAsync(account, session, true, ct);
        }, ct);

        await VerifyAsync("Redis 진행 유실은 409·시작 재시도로 복원하지 않음", async () =>
        {
            var account = await NewAccountAsync(ct);
            var session = await api.StartAsync(account, ct);
            await api.WaveAsync(account, session, 1, 10, ct);
            Check(await cache.KeyDeleteAsync(Key(account, session)).WaitAsync(ct), "해당 테스트 세션의 Redis 키 삭제");
            await RejectWaveAsync(account, session, 2, 20, 409, ct);
            await RejectClaimAsync(account, RewardClients.Request(session), 409, ct);
            Check((await api.StartAsync(account, ct)).SessionId == session.SessionId, "시작 재시도는 유실 세션 유지");
            Check(!await cache.KeyExistsAsync(Key(account, session)).WaitAsync(ct), "클라이언트 값으로 Redis를 재생성하지 않음");
            await AssertUnpaidAsync(account, session, true, ct);
        }, ct);

        await VerifyAsync("동일 세션 4건 동시 청구는 한 번만 지급", async () =>
        {
            var account = await NewAccountAsync(ct);
            var session = await api.StartAsync(account, ct);
            await api.WaveAsync(account, session, 1, 10, ct);
            var request = RewardClients.Request(session);
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<ApiResult<RewardResponse>> ClaimAsync()
            {
                await gate.Task.WaitAsync(ct);
                return await api.ConcurrentClaimAsync(account, request, ct);
            }
            var pending = Enumerable.Range(0, 4).Select(_ => ClaimAsync()).ToArray();
            gate.SetResult();
            var responses = await Task.WhenAll(pending);
            var firstPayments = responses.Where(x => x.StatusCode == 200 && x.Body is { AlreadyClaimed: false }).ToArray();
            Check(firstPayments.Length == 1, "동시 요청 중 최초 지급 응답은 정확히 1건");
            var first = firstPayments[0].Body!;
            TrackPayment(account, first);
            Check(responses.Where(x => x.StatusCode == 200).All(x => x.Body!.AwardedGold == first.AwardedGold), "동시 재청구의 보상액 일치");
            var replay = await api.ClaimAsync(account, request, ct);
            Check(replay.AlreadyClaimed && replay.CurrentGold == expectedGold[account.UserId], "충돌 이후 재청구는 추가 지급 없음");
            result.Checks.Add($"동시 청구 4건: HTTP 200 {responses.Count(x => x.StatusCode == 200)}건, 409 {responses.Count(x => x.StatusCode == 409)}건; 최초 지급 1건");
        }, ct);

        await VerifyAsync("골드 한도 409 뒤 Redis 삭제·변경된 재청구는 SQL 결과 지급", async () =>
        {
            var account = await NewAccountAsync(ct);
            var session = await FreezeAtGoldLimitAsync(account, api, ct);
            Check(await cache.KeyDeleteAsync(Key(account, session)).WaitAsync(ct), "확정된 세션의 Redis 키 삭제");
            await SetGoldAsync(account, 10_000, ct);
            var paid = await api.ClaimAsync(account, new RewardRequest
            { SessionId = session.SessionId, SurvivalTime = 999_999, ClearWave = 99, KillZombies = 999 }, ct);
            TrackPayment(account, paid);
            var saved = await api.GetAsync(account, session.SessionId, ct);
            Check(saved.ClearWave == 1 && saved.KillZombies == 10 && saved.SurvivalTimeSeconds == session.SurvivalTimeSeconds,
                "Redis 유실 뒤에도 SQL 최종 통계 유지");
        }, ct);

        await VerifyAsync("만료 세션 조회·청구 404와 새 세션 시작", async () =>
        {
            var account = await NewAccountAsync(ct);
            var session = await api.StartAsync(account, ct);
            await using var db = await OpenDatabaseAsync(ct);
            await using var expire = new MySqlCommand("UPDATE SurvivalGameSessions SET StartedAtUtc=@started, Version=Version+1 WHERE Id=@id AND PlayerId=@player", db);
            expire.Parameters.AddWithValue("@started", DateTime.UtcNow.AddDays(-4));
            expire.Parameters.AddWithValue("@id", session.SessionId);
            expire.Parameters.AddWithValue("@player", account.UserId);
            Check(await expire.ExecuteNonQueryAsync(ct) == 1, "전용 DB의 해당 테스트 세션만 만료 상태로 배치");
            await probes.SendAsync<bool>("Probe.Session.Expired", HttpMethod.Get, $"api/game-sessions/{session.SessionId}", null, account.Token, ct, 404);
            await RejectClaimAsync(account, RewardClients.Request(session), 404, ct);
            Check((await api.StartAsync(account, ct)).SessionId != session.SessionId, "만료 뒤 새로운 세션 생성");
        }, ct);

        await VerifyAsync("저장 데이터가 없는 계정의 보상 저장 생성", async () =>
        {
            var account = await NewAccountAsync(ct);
            await using var db = await OpenDatabaseAsync(ct);
            await using var remove = new MySqlCommand("DELETE FROM PlayerSaveData WHERE PlayerId=@player", db);
            remove.Parameters.AddWithValue("@player", account.UserId);
            Check(await remove.ExecuteNonQueryAsync(ct) == 1, "전용 검증 계정의 저장 데이터 부재 조건 배치");
            expectedGold[account.UserId] = 0;
            var session = await api.StartAsync(account, ct);
            await api.WaveAsync(account, session, 1, 10, ct);
            TrackPayment(account, await api.ClaimAsync(account, RewardClients.Request(session), ct));
        }, ct);

        await VerifyAsync("실제 Redis 종료: 미완료 503·SQL 확정 지급·지급 완료 재청구", async () =>
        {
            var activeAccount = await NewAccountAsync(ct);
            var active = await api.StartAsync(activeAccount, ct);
            await api.WaveAsync(activeAccount, active, 1, 10, ct);
            var frozenAccount = await NewAccountAsync(ct);
            var frozen = await FreezeAtGoldLimitAsync(frozenAccount, api, ct);
            await SetGoldAsync(frozenAccount, 10_000, ct);
            var paidAccount = prepared.First(x => paidSessions.ContainsKey(x.UserId));
            var paidSession = paidSessions[paidAccount.UserId];
            await redisClient.CloseAsync().WaitAsync(ct);
            await redis.StopAsync();
            redisStopped = true;
            await RejectClaimAsync(activeAccount, RewardClients.Request(active), 503, ct);
            await AssertUnpaidAsync(activeAccount, active, true, ct);
            var paid = await api.ClaimAsync(frozenAccount, RewardClients.Request(frozen), ct);
            TrackPayment(frozenAccount, paid);
            var replay = await api.ClaimAsync(paidAccount, RewardClients.Request(paidSession, 2), ct);
            Check(replay.AlreadyClaimed && replay.CurrentGold == expectedGold[paidAccount.UserId], "Redis 장애 중 지급 완료 재청구는 추가 지급 없음");
            result.Checks.Add("장애 주입 대상은 이번 실행이 시작한 격리 Redis 프로세스이며, 기존 Redis 서비스는 그대로 유지");
        }, ct);

        await VerifyAsync("MySQL 최종 골드·지급 수·원자성·음수 골드 검증", () => CheckDatabaseAsync(ct), ct);
        await VerifyAsync("실행 후 liveness와 장애 상태 health", async () =>
        {
            await probes.SendAsync<bool>("Live.After", HttpMethod.Get, "live", null, null, ct);
            await probes.SendAsync<bool>("Health.After", HttpMethod.Get, "health", null, null, ct, redisStopped ? 503 : 200);
            result.Checks.Add(redisStopped ? "격리 Redis 종료 후 /live 200, /health 503 확인" : "실행 후 /live·/health 200 확인");
        }, ct);
        if (result.Verifications.Any(x => !x.Passed)) result.Failure = "보상 기능 검증 중 실패한 항목이 있습니다.";
    }

    private async Task VerifyAsync(string name, Func<Task> action, CancellationToken ct)
    {
        try
        {
            await action();
            result.Verifications.Add(new(name, true, "통과"));
            Console.WriteLine("PASS: " + name);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            var detail = ex is ApiFailure or InvariantFailure ? ex.Message : ex.GetType().Name;
            result.Verifications.Add(new(name, false, detail));
            Console.WriteLine("FAIL: " + name + " / " + detail);
        }
    }

    private async Task<Account> NewAccountAsync(CancellationToken ct)
    {
        var account = await new AuthClient(probes, mailbox).RegisterAsync(prefix + "p" + ++auxiliary,
            DummyClientRun.GenerateCredential(), ct);
        Check((await new InventoryClient(probes).GetAsync(account, ct)).Gold == 10_000, "추가 검증 계정의 초기 인벤토리 골드");
        expectedGold[account.UserId] = 10_000;
        result.AuxiliaryAccounts++;
        return account;
    }

    private void TrackPayment(Account account, RewardResponse paid)
    {
        Check(!paid.AlreadyClaimed && paid.PlayerId == account.UserId && paid.AwardedGold >= 150, "정상 최초 보상 응답");
        Check(awardedSessions.TryAdd(paid.SessionId, paid.AwardedGold), "테스트 지급 원장에 같은 세션 중복 등록 없음");
        expectedGold[account.UserId] = checked(expectedGold[account.UserId] + paid.AwardedGold);
        Check(paid.CurrentGold == expectedGold[account.UserId], "응답 골드는 최초 보상액만큼 증가");
    }

    private Task<bool> RejectClaimAsync(Account account, RewardRequest request, int status, CancellationToken ct) =>
        probes.SendAsync<bool>("Probe.Reward." + status, HttpMethod.Post, "api/rewards/survival", request, account.Token, ct, status);

    private Task<bool> RejectWaveAsync(Account account, GameSessionResponse session, int wave, int kills, int status, CancellationToken ct) =>
        probes.SendAsync<bool>("Probe.Session.Wave." + status, HttpMethod.Post, $"api/game-sessions/{session.SessionId}/waves",
            RewardClients.WaveRequest(session, wave, kills), account.Token, ct, status);

    private async Task<GameSessionResponse> FreezeAtGoldLimitAsync(Account account, RewardClients api, CancellationToken ct)
    {
        var session = await api.StartAsync(account, ct);
        await api.WaveAsync(account, session, 1, 10, ct);
        await SetGoldAsync(account, int.MaxValue, ct);
        await RejectClaimAsync(account, RewardClients.Request(session), 409, ct);
        var frozen = await api.GetAsync(account, session.SessionId, ct);
        Check(frozen.CompletedAtUtc.HasValue && !frozen.ClaimedAtUtc.HasValue && frozen.ClearWave == 1 && frozen.KillZombies == 10,
            "한도 초과에도 SQL 최종 결과는 확정되고 지급은 미완료");
        await AssertUnpaidAsync(account, frozen, false, ct);
        return frozen;
    }

    private async Task SetGoldAsync(Account account, int gold, CancellationToken ct)
    {
        await using var db = await OpenDatabaseAsync(ct);
        await using var command = new MySqlCommand("UPDATE PlayerSaveData SET Gold=@gold, Version=Version+1 WHERE PlayerId=@player", db);
        command.Parameters.AddWithValue("@gold", gold);
        command.Parameters.AddWithValue("@player", account.UserId);
        Check(await command.ExecuteNonQueryAsync(ct) == 1, "격리 계정의 골드 한도 사전 조건 배치");
        expectedGold[account.UserId] = gold;
    }

    private async Task AssertUnpaidAsync(Account account, GameSessionResponse session, bool active, CancellationToken ct)
    {
        await using var db = await OpenDatabaseAsync(ct);
        await using var command = new MySqlCommand("SELECT s.Gold,g.CompletedAtUtc,g.ClaimedAtUtc,g.AwardedGold FROM PlayerSaveData s JOIN SurvivalGameSessions g ON g.PlayerId=s.PlayerId WHERE s.PlayerId=@player AND g.Id=@id", db);
        command.Parameters.AddWithValue("@player", account.UserId);
        command.Parameters.AddWithValue("@id", session.SessionId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        Check(await reader.ReadAsync(ct) && reader.GetInt32(0) == expectedGold[account.UserId]
            && (!active || reader.IsDBNull(1)) && reader.IsDBNull(2) && reader.IsDBNull(3), "거절·장애 요청은 골드와 지급 상태를 변경하지 않음");
    }

    private async Task CheckDatabaseAsync(CancellationToken ct)
    {
        await using var db = await OpenDatabaseAsync(ct);
        long matching = 0;
        foreach (var (playerId, gold) in expectedGold)
        {
            await using var command = new MySqlCommand("SELECT Gold FROM PlayerSaveData WHERE PlayerId=@player", db);
            command.Parameters.AddWithValue("@player", playerId);
            if (Convert.ToInt64(await command.ExecuteScalarAsync(ct)) == gold) matching++;
        }
        AddDatabaseCheck("예상 골드와 일치하는 계정 수", matching, expectedGold.Count);
        foreach (var (label, sql, expected) in new (string, string, long)[]
        {
            ("등록된 검증 계정 수", "SELECT COUNT(*) FROM Users WHERE UserName LIKE @prefix", expectedGold.Count),
            ("지급 확정 세션 수", "SELECT COUNT(*) FROM SurvivalGameSessions WHERE ClaimedAtUtc IS NOT NULL", awardedSessions.Count),
            ("지급 상태와 보상액 불일치 수", "SELECT COUNT(*) FROM SurvivalGameSessions WHERE (ClaimedAtUtc IS NULL) <> (AwardedGold IS NULL)", 0),
            ("음수 골드 수", "SELECT COUNT(*) FROM PlayerSaveData WHERE Gold<0", 0)
        })
        {
            await using var command = new MySqlCommand(sql, db);
            command.Parameters.AddWithValue("@prefix", prefix + "%");
            AddDatabaseCheck(label, Convert.ToInt64(await command.ExecuteScalarAsync(ct)), expected);
        }
        foreach (var (sessionId, amount) in awardedSessions)
        {
            await using var command = new MySqlCommand("SELECT AwardedGold FROM SurvivalGameSessions WHERE Id=@id AND ClaimedAtUtc IS NOT NULL", db);
            command.Parameters.AddWithValue("@id", sessionId);
            Check(Convert.ToInt64(await command.ExecuteScalarAsync(ct)) == amount, "세션별 SQL 확정 보상액 일치");
        }
        Check(result.DatabaseChecks.All(x => x.Value == result.DatabaseExpected[x.Key]), "전체 계정 골드·지급 원자성·단일 지급의 SQL 검증");
    }

    private void AddDatabaseCheck(string label, long actual, long expected)
    {
        result.DatabaseChecks[label] = actual;
        result.DatabaseExpected[label] = expected;
    }

    private async Task<MySqlConnection> OpenDatabaseAsync(CancellationToken ct)
    {
        var connection = new MySqlConnection(database.DatabaseConnection);
        try { await connection.OpenAsync(ct); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static RedisKey Key(Account account, GameSessionResponse session) => $"game-session:{account.UserId}:{session.SessionId}";
    private static void Check(bool success, string detail) => AuthClient.Check(success, detail);
}
