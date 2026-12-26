using Microsoft.Extensions.Options;
using zombie_survival_3Dgame_Server.GameSession.Models;
using zombie_survival_3Dgame_Server.Options;
using zombie_survival_3Dgame_Server.Reward;

namespace zombie_survival_3Dgame_Server.GameSession.Progress;

public sealed class SessionProgressValidator(
    IGameSessionProgressStore store, TimeProvider clock, IOptions<RedisSessionOptions> options)
{
    public async Task<ProgressResult> ValidateAsync(SurvivalGameSession session, float reportedTime, int wave, int kills,
        bool final, CancellationToken cancellationToken)
    {
        if (final && await store.GetFinalAsync(session, cancellationToken) is { } frozen)
            return new(ProgressStatus.Success, frozen);
        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var elapsed = (now - session.StartedAtUtc).TotalSeconds;
        if (!float.IsFinite(reportedTime) || reportedTime < 0 || wave < 0 || kills < 0 || elapsed < 0
            || reportedTime > elapsed + settings.TimeToleranceSeconds)
            return new(ProgressStatus.InvalidInput);
        // Live wave reports must track the server clock. A final claim may be retried later with the
        // same DTO, so it only has to stay within server time.
        if (!final && elapsed - reportedTime > settings.TimeToleranceSeconds)
            return new(ProgressStatus.InvalidInput);
        var survivalTime = (float)Math.Min(reportedTime, elapsed);
        if (kills > Math.Ceiling(survivalTime * settings.MaxKillsPerSecond)
            || (settings.MinSecondsPerWave > 0 && wave > Math.Floor(survivalTime / settings.MinSecondsPerWave)))
            return new(ProgressStatus.InvalidInput);
        try { _ = RewardCalculator.Calculate(survivalTime, wave, kills); }
        catch (OverflowException) { return new(ProgressStatus.InvalidInput); }
        catch (ArgumentOutOfRangeException) { return new(ProgressStatus.InvalidInput); }
        return await store.UpdateAsync(session, new SessionProgress(survivalTime, wave, kills, now), final, cancellationToken);
    }
}
