using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using zombie_survival_3Dgame_Server.Auth.Models;
using zombie_survival_3Dgame_Server.Data;
using zombie_survival_3Dgame_Server.GameSession;
using zombie_survival_3Dgame_Server.GameSession.Models;
using zombie_survival_3Dgame_Server.GameSession.Progress;
using NSubstitute;
using zombie_survival_3Dgame_Server.Reward;
using zombie_survival_3Dgame_Server.Contracts.Reward;

namespace zombie_survival_3Dgame_Server.Tests.GameSession;

public sealed class SurvivalGameSessionServiceTests
{
    [Fact]
    public async Task GetAsync_DatabaseDatesWithoutKind_ReturnsUtcDates()
    {
        // Given
        using var cancellation = new CancellationTokenSource();
        using var context = CreateContext();
        var clock = new ManualTimeProvider();
        var start = DateTime.SpecifyKind(clock.GetUtcNow().UtcDateTime, DateTimeKind.Unspecified);
        var session = SurvivalGameSession.Start("player-1", start);
        session.Complete(start.AddSeconds(100), 1, 10);
        session.Claim(450, start.AddSeconds(100));
        context.SurvivalGameSessions.Add(session);
        await context.SaveChangesAsync(cancellation.Token);
        // When
        var response = await SessionTestServices.Session(context, clock).GetAsync("player-1", session.Id, cancellation.Token);
        // Then
        response!.StartedAtUtc.Kind.Should().Be(DateTimeKind.Utc);
        response.CompletedAtUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        response.ClaimedAtUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task StartAsync_ExistingActiveSession_ReturnsSameSession()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        context.Users.Add(new AppUser { Id = "player-1" });
        await context.SaveChangesAsync(cancellationToken);
        var clock = new ManualTimeProvider();
        var store = SessionTestServices.StoreWithProgress(new SessionProgress(0, 0, 0, clock.GetUtcNow().UtcDateTime));
        var service = SessionTestServices.Session(context, clock, store);
        var first = await service.StartAsync("player-1", cancellationToken);

        // When
        var second = await service.StartAsync("player-1", cancellationToken);

        // Then
        second!.SessionId.Should().Be(first!.SessionId);
        (await context.SurvivalGameSessions.CountAsync(cancellationToken)).Should().Be(1);
    }

    [Fact]
    public async Task StartAsync_ActiveSessionLostRedisProgress_ReplacesSession()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        context.Users.Add(new AppUser { Id = "player-1" });
        await context.SaveChangesAsync(cancellationToken);
        var store = SessionTestServices.Store();
        var service = SessionTestServices.Session(context, new ManualTimeProvider(), store);
        var first = await service.StartAsync("player-1", cancellationToken);

        // When
        var second = await service.StartAsync("player-1", cancellationToken);

        // Then
        second!.SessionId.Should().NotBe(first!.SessionId);
        (await context.SurvivalGameSessions.SingleAsync(cancellationToken)).Id.Should().Be(second.SessionId);
        await store.Received(1).RemoveAsync("player-1", first.SessionId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AbandonAsync_ActiveSession_RecordsCheckpointWithoutRewardAndAllowsNewStart()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        context.Users.Add(new AppUser { Id = "player-1" });
        await context.SaveChangesAsync(cancellationToken);
        var clock = new ManualTimeProvider();
        var store = SessionTestServices.StoreWithProgress(new SessionProgress(60, 3, 40, clock.GetUtcNow().UtcDateTime));
        var service = SessionTestServices.Session(context, clock, store);
        var started = await service.StartAsync("player-1", cancellationToken);
        clock.Advance(TimeSpan.FromSeconds(90));

        // When
        var abandoned = await service.AbandonAsync("player-1", started!.SessionId, cancellationToken);
        var next = await service.StartAsync("player-1", cancellationToken);
        var reward = await SessionTestServices.Reward(context, clock).ClaimAsync("player-1",
            new RewardRequest { SessionId = started.SessionId, SurvivalTime = 60, ClearWave = 3, KillZombies = 40 }, cancellationToken);

        // Then
        abandoned!.CompletedAtUtc.Should().NotBeNull();
        abandoned.AwardedGold.Should().Be(0);
        reward.Response!.AwardedGold.Should().Be(0);
        reward.Response.AlreadyClaimed.Should().BeTrue();
        abandoned.ClearWave.Should().Be(3);
        abandoned.KillZombies.Should().Be(40);
        abandoned.SurvivalTimeSeconds.Should().Be(60);
        next!.SessionId.Should().NotBe(started.SessionId);
    }

    [Fact]
    public async Task AbandonAsync_OtherPlayer_ReturnsNull()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        var clock = new ManualTimeProvider();
        var session = SurvivalGameSession.Start("player-1", clock.GetUtcNow().UtcDateTime);
        context.SurvivalGameSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);

        // When
        var result = await SessionTestServices.Session(context, clock).AbandonAsync("player-2", session.Id, cancellationToken);

        // Then
        result.Should().BeNull();
        session.CompletedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task StartAsync_AccountMissing_DoesNotCreateSession()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        var service = SessionTestServices.Session(context, new ManualTimeProvider());

        // When
        var result = await service.StartAsync("unknown", cancellationToken);

        // Then
        result.Should().BeNull();
        (await context.SurvivalGameSessions.CountAsync(cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task CompleteAsync_ServerClock_RecordsElapsedTimeAndAllowsReward()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        context.Users.Add(new AppUser { Id = "player-1" });
        await context.SaveChangesAsync(cancellationToken);
        var clock = new ManualTimeProvider();
        var service = SessionTestServices.Session(context, clock);
        var started = await service.StartAsync("player-1", cancellationToken);
        clock.Advance(TimeSpan.FromSeconds(100.25));

        // When
        var completed = await service.CompleteAsync("player-1", started!.SessionId, 2, 10, cancellationToken);
        var reward = await SessionTestServices.Reward(context, clock)
            .ClaimAsync("player-1", new RewardRequest { SessionId = started.SessionId, SurvivalTime = 0, ClearWave = 0, KillZombies = 0 }, cancellationToken);

        // Then
        completed!.SurvivalTimeSeconds.Should().Be(100.25f);
        completed.CompletedAtUtc.Should().Be(clock.GetUtcNow().UtcDateTime);
        reward.Response!.AwardedGold.Should().Be(550);
        (await context.SurvivalGameSessions.SingleAsync(cancellationToken)).ActivePlayerId.Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_OtherPlayer_CannotReadSession()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        var session = SurvivalGameSession.Start("player-1", DateTime.UtcNow);
        context.SurvivalGameSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);
        var service = SessionTestServices.Session(context, new ManualTimeProvider());

        // When
        var result = await service.GetAsync("player-2", session.Id, cancellationToken);

        // Then
        result.Should().BeNull();
    }

    [Fact]
    public async Task CompleteAsync_OtherPlayer_DoesNotChangeSession()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        var clock = new ManualTimeProvider();
        var session = SurvivalGameSession.Start("player-1", clock.GetUtcNow().UtcDateTime);
        context.SurvivalGameSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);
        var service = SessionTestServices.Session(context, clock);

        // When
        var result = await service.CompleteAsync("player-2", session.Id, 100, 10000, cancellationToken);

        // Then
        result.Should().BeNull();
        session.CompletedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task CompleteAsync_RepeatedCompletion_RejectsResultChanges()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        var clock = new ManualTimeProvider();
        var session = SurvivalGameSession.Start("player-1", clock.GetUtcNow().UtcDateTime);
        context.SurvivalGameSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);
        var service = SessionTestServices.Session(context, clock);
        await service.CompleteAsync("player-1", session.Id, 2, 10, cancellationToken);

        // When
        var act = () => service.CompleteAsync("player-1", session.Id, 100, 10000, cancellationToken);

        // Then
        await act.Should().ThrowAsync<InvalidOperationException>();
        session.ClearWave.Should().Be(2);
        session.KillZombies.Should().Be(10);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public async Task CompleteAsync_InvalidServerResult_DoesNotCompleteSession(int clearWave, int killZombies)
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        using var context = CreateContext();
        var clock = new ManualTimeProvider();
        var session = SurvivalGameSession.Start("player-1", clock.GetUtcNow().UtcDateTime);
        context.SurvivalGameSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);
        var service = SessionTestServices.Session(context, clock);

        // When
        var act = () => service.CompleteAsync("player-1", session.Id, clearWave, killZombies, cancellationToken);

        // Then
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        session.CompletedAtUtc.Should().BeNull();
        session.Version.Should().Be(0);
    }

    [Fact]
    public async Task SaveChangesAsync_StaleSessionClaim_RejectsConcurrencyConflict()
    {
        // Given
        using var requestCancellation = new CancellationTokenSource();
        var cancellationToken = requestCancellation.Token;
        var options = new DbContextOptionsBuilder<GameDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        using var first = new GameDbContext(options);
        var session = SurvivalGameSession.Start("player-1", DateTime.UtcNow);
        session.Complete(session.StartedAtUtc.AddSeconds(100), 2, 10);
        first.SurvivalGameSessions.Add(session);
        await first.SaveChangesAsync(cancellationToken);
        using var second = new GameDbContext(options);
        var staleSession = await second.SurvivalGameSessions.SingleAsync(cancellationToken);
        session.Claim(550, DateTime.UtcNow);
        await first.SaveChangesAsync(cancellationToken);

        // When
        staleSession.Claim(550, DateTime.UtcNow);
        var act = () => second.SaveChangesAsync(cancellationToken);

        // Then
        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();
        first.ChangeTracker.Clear();
        (await first.SurvivalGameSessions.SingleAsync(cancellationToken)).Version.Should().Be(2);
    }

    [Fact]
    public void Model_ActiveSession_HasUniquePlayerIndexAndConcurrencyVersion()
    {
        // Given
        using var context = CreateContext();

        // When
        var entity = context.Model.FindEntityType(typeof(SurvivalGameSession))!;
        var activeIndex = entity.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == "ActivePlayerId");

        // Then
        activeIndex.IsUnique.Should().BeTrue();
        entity.FindProperty("Version")!.IsConcurrencyToken.Should().BeTrue();
    }

    private static GameDbContext CreateContext() => new(
        new DbContextOptionsBuilder<GameDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
    }
}
