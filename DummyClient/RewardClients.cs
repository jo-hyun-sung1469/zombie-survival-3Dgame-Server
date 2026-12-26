using zombie_survival_3Dgame_Server.Contracts.GameSession;
using zombie_survival_3Dgame_Server.Contracts.Reward;

namespace DummyClient;

internal sealed class RewardClients(ApiTransport api)
{
    public Task<GameSessionResponse> StartAsync(Account account, CancellationToken ct) =>
        api.SendAsync<GameSessionResponse>("Session.Start", HttpMethod.Post, "api/game-sessions", null, account.Token, ct);

    public Task<GameSessionResponse> GetAsync(Account account, string sessionId, CancellationToken ct) =>
        api.SendAsync<GameSessionResponse>("Session.Get", HttpMethod.Get, $"api/game-sessions/{sessionId}", null, account.Token, ct);

    public Task<WaveProgressResponse> WaveAsync(Account account, GameSessionResponse session, int wave, int kills, CancellationToken ct) =>
        api.SendAsync<WaveProgressResponse>("Session.Wave", HttpMethod.Post, $"api/game-sessions/{session.SessionId}/waves",
            WaveRequest(session, wave, kills), account.Token, ct);

    public Task<RewardResponse> ClaimAsync(Account account, RewardRequest request, CancellationToken ct) =>
        api.SendAsync<RewardResponse>("Reward.Claim", HttpMethod.Post, "api/rewards/survival", request, account.Token, ct);

    public Task<ApiResult<RewardResponse>> ConcurrentClaimAsync(Account account, RewardRequest request, CancellationToken ct) =>
        api.SendResultAsync<RewardResponse>("Reward.ConcurrentClaim", HttpMethod.Post, "api/rewards/survival",
            request, account.Token, ct, [200, 409]);

    public static float Elapsed(GameSessionResponse session) =>
        (float)Math.Max(0, (DateTime.UtcNow - session.StartedAtUtc).TotalSeconds);

    public static WaveProgressRequest WaveRequest(GameSessionResponse session, int wave, int kills) => new()
    { ClearWave = wave, KillZombies = kills, SurvivalTimeSeconds = Elapsed(session) };

    public static RewardRequest Request(GameSessionResponse session, int wave = 1, int kills = 10) => new()
    { SessionId = session.SessionId, SurvivalTime = Elapsed(session), ClearWave = wave, KillZombies = kills };
}
