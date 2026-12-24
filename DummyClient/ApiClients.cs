using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using zombie_survival_3Dgame_Server.Contracts.Auth;
using zombie_survival_3Dgame_Server.Contracts.Gacha;
using zombie_survival_3Dgame_Server.Contracts.Inventory;
using zombie_survival_3Dgame_Server.Contracts.Player;

namespace DummyClient;

internal sealed class ApiFailure(string message) : Exception(message);
internal sealed class InvariantFailure(string message) : Exception(message);
internal sealed record Account(string UserName, string Credential, string UserId, string Token);
internal sealed record ApiResult<T>(int StatusCode, T? Body);

internal sealed class ApiTransport(HttpClient client, RunMetrics metrics)
{
    public async Task<T> SendAsync<T>(string operation, HttpMethod method, string path,
        object? body, string? token, CancellationToken cancellationToken, int expectedStatus = 200)
    {
        var result = await SendResultAsync<T>(operation, method, path, body, token, cancellationToken, [expectedStatus]);
        return result.Body!;
    }

    public async Task<ApiResult<T>> SendResultAsync<T>(string operation, HttpMethod method, string path,
        object? body, string? token, CancellationToken cancellationToken, IReadOnlyCollection<int> expectedStatuses)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var started = Stopwatch.GetTimestamp();
        var status = 0;
        string? error = null;
        metrics.EnterRequest();
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            status = (int)response.StatusCode;
            if (!expectedStatuses.Contains(status))
            {
                error = $"HTTP {status}, expected {string.Join(", ", expectedStatuses)}";
                throw new ApiFailure($"{operation}: {error}");
            }
            if (typeof(T) == typeof(bool)) return new(status, (T)(object)true);
            if (!response.IsSuccessStatusCode) return new(status, default);
            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                        ?? throw new JsonException("응답 JSON이 null입니다.");
            return new(status, value);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            error = "Timeout";
            throw new ApiFailure($"{operation}: Timeout");
        }
        catch (OperationCanceledException)
        {
            error = "Cancelled";
            throw;
        }
        catch (HttpRequestException ex)
        {
            error = $"Transport/{ex.HttpRequestError}";
            throw new ApiFailure($"{operation}: {error}");
        }
        catch (JsonException)
        {
            error = "InvalidJson";
            throw new ApiFailure($"{operation}: InvalidJson");
        }
        finally
        {
            metrics.Record(operation, Stopwatch.GetElapsedTime(started).TotalMilliseconds, status, error);
            metrics.ExitRequest();
        }
    }
}

internal sealed class AuthClient(ApiTransport api, TestMailbox mailbox)
{
    public async Task<Account> RegisterAsync(string name, string credential, CancellationToken ct)
    {
        var availability = await api.SendAsync<UserNameAvailabilityResponse>("Auth.Username", HttpMethod.Get,
            $"api/auth/register/username-availability?userName={Uri.EscapeDataString(name)}", null, null, ct);
        Check(availability.IsAvailable, "새 계정 닉네임 사용 가능 여부");
        var email = $"{name}@example.invalid";
        var sent = await api.SendAsync<RegisterEmailCodeResponse>("Auth.EmailCode", HttpMethod.Post,
            "api/auth/register/email-code", new SendRegisterEmailCodeRequest { Email = email }, null, ct);
        await api.SendAsync<VerifyRegisterEmailCodeResponse>("Auth.VerifyCode", HttpMethod.Post,
            "api/auth/register/email-code/verify", new VerifyRegisterEmailCodeRequest
            { EmailVerificationId = sent.EmailVerificationId, Code = mailbox.Take(email) }, null, ct);
        var registered = await api.SendAsync<RegisterResponse>("Auth.Register", HttpMethod.Post,
            "api/auth/register", new Dictionary<string, object>
            { ["userName"] = name, ["email"] = email, ["emailVerificationId"] = sent.EmailVerificationId,
                ["password"] = credential }, null, ct, 201);
        var login = await LoginAsync(name, credential, ct);
        Check(login.UserName == name && !string.IsNullOrWhiteSpace(login.AccessToken), "가입 계정의 로그인 응답");
        return new Account(name, credential, registered.UserId, login.AccessToken);
    }

    public Task<LoginResponse> LoginAsync(string name, string credential, CancellationToken ct) =>
        api.SendAsync<LoginResponse>("Auth.Login", HttpMethod.Post, "api/auth/login",
            new Dictionary<string, string> { ["userName"] = name, ["password"] = credential }, null, ct);

    public async Task MeAsync(Account account, CancellationToken ct)
    {
        var me = await api.SendAsync<JsonElement>("Auth.Me", HttpMethod.Get, "api/auth/me", null, account.Token, ct);
        Check(me.GetProperty("userId").GetString() == account.UserId, "JWT 사용자 식별자");
    }

    internal static void Check(bool condition, string invariant)
    {
        if (!condition) throw new InvariantFailure(invariant);
    }
}

internal sealed class PlayerClient(ApiTransport api)
{
    public Task<PlayerStatsResponse> GetAsync(Account account, CancellationToken ct) =>
        api.SendAsync<PlayerStatsResponse>("Player.Stats", HttpMethod.Get, "api/player/stats/me", null, account.Token, ct);
    public Task<UpgradePlayerStatResponse> UpgradeAsync(Account account, CancellationToken ct) =>
        api.SendAsync<UpgradePlayerStatResponse>("Player.Upgrade", HttpMethod.Post, "api/player/stats/upgrades",
            new UpgradePlayerStatRequest { StatName = "AttackPower" }, account.Token, ct);
}

internal sealed class GachaClient(ApiTransport api)
{
    public Task<GachaPoolResponse> GetAsync(Account account, CancellationToken ct) =>
        api.SendAsync<GachaPoolResponse>("Gacha.Pool", HttpMethod.Get, "api/gacha/pool", null, account.Token, ct);
    public Task<GachaPullResponse> PullAsync(Account account, CancellationToken ct) =>
        api.SendAsync<GachaPullResponse>("Gacha.Pull", HttpMethod.Post, "api/gacha/pull", null, account.Token, ct);
}

internal sealed class InventoryClient(ApiTransport api)
{
    public Task<PlayerSaveResponse> GetAsync(Account account, CancellationToken ct) =>
        api.SendAsync<PlayerSaveResponse>("Inventory.Read", HttpMethod.Get, "api/player-data/me", null, account.Token, ct);
}

internal sealed class ClientScenario(ApiTransport api, TestMailbox mailbox)
{
    public AuthClient Auth { get; } = new(api, mailbox);
    private readonly PlayerClient player = new(api);
    private readonly GachaClient gacha = new(api);
    private readonly InventoryClient inventory = new(api);

    public async Task ExecuteAsync(Account account, CancellationToken ct)
    {
        await Auth.MeAsync(account, ct);
        var beforeStats = await player.GetAsync(account, ct);
        var beforeInventory = await inventory.GetAsync(account, ct);
        var beforePool = await gacha.GetAsync(account, ct);
        AuthClient.Check(beforeStats.PlayerId == account.UserId && beforeInventory.PlayerId == account.UserId,
            "Player/Inventory 사용자 격리");
        AuthClient.Check(beforeInventory.Gold == beforePool.CurrentGold && beforeInventory.Gold == 10_000,
            "초기 골드 일관성");

        var upgrade = await player.UpgradeAsync(account, ct);
        var pull = await gacha.PullAsync(account, ct);
        var afterStats = await player.GetAsync(account, ct);
        var afterPool = await gacha.GetAsync(account, ct);
        var afterInventory = await inventory.GetAsync(account, ct);
        var beforeLevel = beforeStats.StatUpgrades.Single(x => x.StatName == "AttackPower").Level;
        var afterLevel = afterStats.StatUpgrades.Single(x => x.StatName == "AttackPower").Level;
        AuthClient.Check(upgrade.CurrentLevel == beforeLevel + 1 && afterLevel == upgrade.CurrentLevel
                         && afterStats.AttackPower == upgrade.Stats.AttackPower
                         && afterStats.AttackPower == beforeStats.AttackPower + 5,
            "강화 레벨·공격력 영속성");
        AuthClient.Check(upgrade.UpgradeCost == 150 && beforePool.PullCost == 100
                         && upgrade.CurrentGold == beforeInventory.Gold - upgrade.UpgradeCost
                         && afterInventory.Gold == upgrade.CurrentGold - beforePool.PullCost
                         && afterInventory.Gold == pull.CurrentGold && afterPool.CurrentGold == afterInventory.Gold,
            "강화·가챠 골드 차감 일관성");
        AuthClient.Check(afterInventory.WeaponStates.TryGetValue(pull.RewardName, out var owned) && owned
                         && afterPool.RemainingRewardCount == beforePool.RemainingRewardCount - 1
                         && pull.RemainingRewardCount == afterPool.RemainingRewardCount,
            "가챠 보상 소유·남은 보상 개수 영속성");

        var login = await Auth.LoginAsync(account.UserName, account.Credential, ct);
        AuthClient.Check(login.UserName == account.UserName, "부하 중 재로그인");
    }
}
