using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using Player.Application.Features.GameSessionUseCase.GetSessionSnapshot;
using Player.Application.Features.HeroUseCase.DeleteHero;
using Player.Application.Ports;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Persistence.Repositories;

namespace Player.Test.Integration.Players;

/// <summary>The state of a session is tracked, read back and protected, against PostgreSQL.</summary>
[Collection(PlayerEndpointCollection.Name)]
public sealed class SessionLifecycleIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task GetSessionSnapshot_AfterTheLobbyWasCreated_ReturnsItsStateHeroesAndCreationDate()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("lifecycle");
        DateTimeOffset before = DateTimeOffset.UtcNow.AddMinutes(-1);
        GameSessionSnapshot created = await fixture.CreateLobbyAsync(playerId, heroId);

        GameSessionSnapshot snapshot = await ReadAsync(playerId, created.SessionId);

        snapshot.State.Should().Be("Lobby");
        snapshot.Members.Should().ContainSingle(member => member.Id == heroId);
        snapshot.CreatedAt.Should().BeAfter(before);
        snapshot.StartedAt.Should().BeNull();
        snapshot.EndedAt.Should().BeNull();
        snapshot.FailureReason.Should().BeNull();
    }

    [Theory]
    [InlineData(RunOutcome.Lost, "Defeated", "Defeat")]
    [InlineData(RunOutcome.Won, "Completed", "Victory")]
    [InlineData(RunOutcome.Abandoned, "Abandoned", "PlayerAbandoned")]
    public async Task GetSessionSnapshot_WhenTheRunEnds_ReturnsTheTerminalStateAndItsReason(
        RunOutcome outcome,
        string expectedState,
        string expectedReason
    )
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("lifecycle");
        (Guid sessionId, Guid runId, _) = await StartedSessionAsync(playerId, heroId);

        await EndRunAsync(sessionId, runId, outcome);

        GameSessionSnapshot snapshot = await ReadAsync(playerId, sessionId);
        snapshot.State.Should().Be(expectedState);
        snapshot.FailureReason.Should().Be(expectedReason);
        snapshot.EndedAt.Should().NotBeNull();
        snapshot.StartedAt.Should().NotBeNull();
        (await fixture.CreateLobbyAsync(playerId, heroId))
            .State.Should()
            .Be("Lobby", "the hero is released once the session ended");
    }

    [Fact]
    public async Task Transitions_EveryStateChange_IsPersistedInOrderWithItsCauseActorAndDate()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("lifecycle");
        (Guid sessionId, _, DateTimeOffset started) = await StartedSessionAsync(playerId, heroId);
        await ChangeAsync(sessionId, (repository, session) =>
        {
            GameSessionTransitions.Apply(
                repository,
                session,
                GameSessionStatus.Paused,
                "PlayerPaused",
                "player",
                started.AddSeconds(1)
            );
            GameSessionTermination.Close(
                repository,
                session,
                GameSessionStatus.Abandoned,
                "PlayerAbandoned",
                "player",
                started.AddSeconds(2)
            );
        });

        await fixture.AssertAsync(context =>
        {
            List<GameSessionTransition> trace = context
                .GameSessionTransitions.Where(transition => transition.SessionId == sessionId)
                .AsEnumerable()
                .OrderBy(transition => transition.OccurredAt)
                .ToList();

            trace
                .Select(t => (t.SourceStatus, t.TargetStatus, t.Cause, t.Actor))
                .Should()
                .Equal(
                    (GameSessionStatus.None, GameSessionStatus.Lobby, "LobbyCreated", "player"),
                    (
                        GameSessionStatus.Lobby,
                        GameSessionStatus.Active,
                        "DungeonRunCreated",
                        "dungeon"
                    ),
                    (GameSessionStatus.Active, GameSessionStatus.Paused, "PlayerPaused", "player"),
                    (
                        GameSessionStatus.Paused,
                        GameSessionStatus.Abandoned,
                        "PlayerAbandoned",
                        "player"
                    )
                );
            trace
                .Skip(1)
                .Select(t => t.OccurredAt)
                .Should()
                .Equal(started, started.AddSeconds(1), started.AddSeconds(2));
        });
    }

    [Fact]
    public async Task Transitions_AnInvalidMove_IsRefusedAndNothingIsPersisted()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("lifecycle");
        GameSessionSnapshot created = await fixture.CreateLobbyAsync(playerId, heroId);

        Func<Task> action = () =>
            ChangeAsync(created.SessionId, (repository, session) =>
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Paused,
                    "PlayerPaused",
                    "player",
                    DateTimeOffset.UtcNow
                )
            );

        await action.Should().ThrowAsync<InvalidSessionTransitionException>();
        (await ReadAsync(playerId, created.SessionId)).State.Should().Be("Lobby");
        await fixture.AssertAsync(context =>
            context
                .GameSessionTransitions.Count(t => t.SessionId == created.SessionId)
                .Should()
                .Be(1, "only the lobby creation is on record")
        );
    }

    [Fact]
    public async Task CreateSoloLobby_WhileTheSessionIsPaused_StillRefusesTheHero()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("lifecycle");
        Guid sessionId = await PausedSessionAsync(playerId, heroId);

        Func<Task> secondStart = () => fixture.CreateLobbyAsync(playerId, heroId);

        (await secondStart.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(sessionId);
    }

    [Fact]
    public async Task DeleteHero_WhileTheSessionIsPaused_IsRefusedAsARunningSession()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("lifecycle");
        await PausedSessionAsync(playerId, heroId);

        Func<Task> action = () =>
            fixture.InScopeAsync(services =>
                services
                    .GetRequiredService<ISender>()
                    .Send<DeleteHeroResult>(new DeleteHeroCommand(playerId, heroId))
            );

        await action.Should().ThrowAsync<ConflictException>();
    }

    private async Task<(Guid SessionId, Guid RunId, DateTimeOffset StartedAt)> StartedSessionAsync(
        Guid playerId,
        Guid heroId
    )
    {
        GameSessionSnapshot created = await fixture.CreateLobbyAsync(playerId, heroId);
        Guid runId = Guid.NewGuid();
        // After the lobby creation, in whole microseconds so that PostgreSQL returns it unchanged.
        DateTimeOffset started = new(DateTimeOffset.UtcNow.Ticks / 10 * 10, TimeSpan.Zero);
        await ChangeAsync(created.SessionId, (repository, session) =>
        {
            session.DungeonRunId = runId;
            session.StartedAt = started;
            GameSessionTransitions.Apply(
                repository,
                session,
                GameSessionStatus.Active,
                "DungeonRunCreated",
                "dungeon",
                started
            );
        });
        return (created.SessionId, runId, started);
    }

    private async Task<Guid> PausedSessionAsync(Guid playerId, Guid heroId)
    {
        (Guid sessionId, _, DateTimeOffset started) = await StartedSessionAsync(playerId, heroId);
        await ChangeAsync(sessionId, (repository, session) =>
            GameSessionTransitions.Apply(
                repository,
                session,
                GameSessionStatus.Paused,
                "PlayerPaused",
                "player",
                started.AddSeconds(1)
            )
        );
        return sessionId;
    }

    private Task<int> EndRunAsync(Guid sessionId, Guid runId, RunOutcome outcome) =>
        fixture.InScopeAsync(async services =>
        {
            await services
                .GetRequiredService<ISender>()
                .Send(
                    new CloseEndedRunCommand(
                        sessionId,
                        runId,
                        outcome,
                        FinalFloorNumber: 1,
                        DateTimeOffset.UtcNow,
                        new HashSet<DungeonParticipant>()
                    )
                );
            return 0;
        });

    private Task<GameSessionSnapshot> ReadAsync(Guid playerId, Guid sessionId) =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send(new GetSessionSnapshotQuery(playerId, sessionId))
        );

    private Task<int> ChangeAsync(
        Guid sessionId,
        Action<GameSessionRepository, GameSession> change
    ) =>
        fixture.InScopeAsync(async services =>
        {
            PlayerDbContext context = services.GetRequiredService<PlayerDbContext>();
            GameSession session = await context
                .GameSessions.Include(x => x.Members)
                .SingleAsync(x => x.Id == sessionId);
            change(new GameSessionRepository(context), session);
            await context.SaveChangesAsync();
            return 0;
        });
}
