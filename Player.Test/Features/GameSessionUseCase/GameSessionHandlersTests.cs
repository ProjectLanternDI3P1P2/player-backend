using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.ChangeSessionHero;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Application.Features.GameSessionUseCase.StartSession;
using Player.Application.Ports;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class GameSessionHandlersTests
{
    [Fact]
    public async Task CreateSoloLobby_CreatesALobbyWithoutCreatingADungeonRun()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid commandId = Guid.NewGuid();
        var repository = CreateRepository(playerId, heroId);
        OutboxMessage? message = null;
        repository
            .Setup(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()))
            .Callback<OutboxMessage>(outboxMessage => message = outboxMessage);
        var handler = new CreateSoloLobbyCommandHandler(repository.Object, new FixedClock());

        GameSessionSnapshot result = await handler.Handle(
            new CreateSoloLobbyCommand(playerId, heroId, null, commandId),
            TestContext.Current.CancellationToken
        );

        result.State.Should().Be("Lobby");
        result.CreatedAt.Should().Be(new DateTimeOffset(2026, 9, 30, 12, 0, 0, TimeSpan.Zero));
        result.DungeonRunId.Should().BeNull();
        result.CreatorPlayerId.Should().Be(playerId);
        result.Members.Should().ContainSingle(member => member.Id == heroId);
        repository.Verify(
            x => x.Add(It.Is<GameSession>(session => session.Status == GameSessionStatus.Lobby)),
            Times.Once
        );
        repository.Verify(
            x =>
                x.AddTransition(
                    It.Is<GameSessionTransition>(transition =>
                        transition.SourceStatus == GameSessionStatus.None
                        && transition.TargetStatus == GameSessionStatus.Lobby
                        && transition.Cause == "LobbyCreated"
                        && transition.Actor == "player"
                    )
                ),
            Times.Once
        );
        message.Should().NotBeNull();
        message!.RoutingKey.Should().Be("player.game-session-participant-joined.v1");
        var envelope = GameEventEnvelope.Parser.ParseFrom(message.Body);
        GameEventContract.Validate(envelope).Should().BeEmpty();
        envelope.MessageId.Should().Be(message.MessageId.ToString("D"));
        envelope.TransactionId.Should().Be(message.TransactionId.ToString("D"));
        envelope.CorrelationId.Should().Be(result.SessionId.ToString("D"));
        envelope.CausationId.Should().Be(commandId.ToString("D"));
        envelope.ParticipantJoined.GameSessionId.Should().Be(result.SessionId.ToString("D"));
        envelope.ParticipantJoined.Actor.PlayerId.Should().Be(playerId.ToString("D"));
        envelope.ParticipantJoined.Actor.HeroId.Should().Be(heroId.ToString("D"));
        envelope.ParticipantJoined.IsCreator.Should().BeTrue();
    }

    [Fact]
    public async Task CreateSoloLobby_WithAReplaySeed_StoresTheNormalizedSeed()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        var repository = CreateRepository(playerId, heroId);
        var handler = new CreateSoloLobbyCommandHandler(repository.Object, new FixedClock());

        GameSessionSnapshot result = await handler.Handle(
            new CreateSoloLobbyCommand(playerId, heroId, "  0kx4-m2t9-qz7pa  ", Guid.NewGuid()),
            TestContext.Current.CancellationToken
        );

        result.DungeonSeed.Should().Be("0KX4-M2T9-QZ7PA");
    }

    [Fact]
    public async Task StartSession_ByCreator_CreatesTheDungeonRunAndLocksTheLobby()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var repository = CreateRepository(playerId, heroId);
        Guid commandId = Guid.NewGuid();
        GameSession session = Lobby(sessionId, playerId, heroId, "0KX4-M2T9-QZ7PA");
        repository
            .Setup(x => x.GetByIdForUpdateAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var dungeon = new Mock<IDungeonClient>();
        dungeon
            .Setup(x =>
                x.StartRunAsync(
                    It.Is<DungeonRunStart>(start =>
                        start.CommandId == commandId
                        && start.SessionId == sessionId
                        && start.RequestedByPlayerId == playerId
                        && start.CreatorPlayerId == session.OwnerPlayerId
                        && start.Participants.Single() == new DungeonParticipant(heroId, playerId)
                        && start.DungeonLevel == 1
                        && start.Seed == "0KX4-M2T9-QZ7PA"
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new DungeonRun(Guid.NewGuid(), "seed"));
        var handler = new StartSessionCommandHandler(
            repository.Object,
            dungeon.Object,
            new FixedClock()
        );

        GameSessionSnapshot result = await handler.Handle(
            new StartSessionCommand(playerId, sessionId, commandId),
            TestContext.Current.CancellationToken
        );

        result.State.Should().Be("Active");
        result.StartedAt.Should().Be(new DateTimeOffset(2026, 9, 30, 12, 0, 0, TimeSpan.Zero));
        result.LastActiveAt.Should().Be(result.StartedAt);
        result.DungeonRunId.Should().NotBeNull();
        repository.Verify(
            x =>
                x.AddTransition(
                    It.Is<GameSessionTransition>(transition =>
                        transition.SourceStatus == GameSessionStatus.Lobby
                        && transition.TargetStatus == GameSessionStatus.Active
                    )
                ),
            Times.Once
        );
        dungeon.Verify(
            x => x.StartRunAsync(It.IsAny<DungeonRunStart>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Fact]
    public async Task StartSession_ByNonCreator_IsRejected()
    {
        Guid creatorId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var repository = CreateRepository(creatorId, heroId);
        repository
            .Setup(x => x.GetByIdForUpdateAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Lobby(sessionId, creatorId, heroId));
        var handler = new StartSessionCommandHandler(
            repository.Object,
            new Mock<IDungeonClient>(MockBehavior.Strict).Object,
            new FixedClock()
        );

        Func<Task> action = () =>
            handler.Handle(
                new StartSessionCommand(Guid.NewGuid(), sessionId, Guid.NewGuid()),
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task StartSession_WhenDungeonIsUnavailable_LeavesTheLobbyRetryable()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var repository = CreateRepository(playerId, heroId);
        GameSession session = Lobby(sessionId, playerId, heroId);
        repository
            .Setup(x => x.GetByIdForUpdateAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var dungeon = new Mock<IDungeonClient>();
        dungeon
            .Setup(x => x.StartRunAsync(It.IsAny<DungeonRunStart>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException());
        var handler = new StartSessionCommandHandler(
            repository.Object,
            dungeon.Object,
            new FixedClock()
        );

        Func<Task> action = () =>
            handler.Handle(
                new StartSessionCommand(playerId, sessionId, Guid.NewGuid()),
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<InvalidOperationException>();
        session.Status.Should().Be(GameSessionStatus.Lobby);
        session.DungeonRunId.Should().BeNull();
    }

    [Fact]
    public async Task ChangeSessionHero_ByCreator_ReplacesTheLobbyRoster()
    {
        Guid playerId = Guid.NewGuid();
        Guid previousHeroId = Guid.NewGuid();
        Guid replacementHeroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var repository = CreateRepository(playerId, previousHeroId);
        GameSession lobby = Lobby(sessionId, playerId, previousHeroId);
        repository
            .Setup(x => x.GetByIdForUpdateAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lobby);
        repository
            .Setup(x =>
                x.GetActiveHeroForUpdateAsync(
                    replacementHeroId,
                    playerId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Hero
                {
                    Id = replacementHeroId,
                    PlayerId = playerId,
                    Name = "Morgana",
                    ClassCode = "mage",
                    Level = 2,
                }
            );
        repository
            .Setup(x =>
                x.FindOpenSessionIdForHeroAsync(replacementHeroId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Guid?)null);
        var handler = new ChangeSessionHeroCommandHandler(repository.Object, new FixedClock());

        GameSessionSnapshot result = await handler.Handle(
            new ChangeSessionHeroCommand(playerId, sessionId, replacementHeroId, Guid.NewGuid()),
            TestContext.Current.CancellationToken
        );

        result.Members.Should().ContainSingle(member => member.Id == replacementHeroId);
        repository.Verify(
            x =>
                x.RemoveMember(It.Is<GameSessionMember>(member => member.HeroId == previousHeroId)),
            Times.Once
        );
        repository.Verify(
            x =>
                x.AddMember(It.Is<GameSessionMember>(member => member.HeroId == replacementHeroId)),
            Times.Once
        );
    }

    [Fact]
    public async Task ChangeSessionHero_ByNonCreator_IsRejected()
    {
        Guid creatorId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var repository = CreateRepository(creatorId, heroId);
        repository
            .Setup(x => x.GetByIdForUpdateAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Lobby(sessionId, creatorId, heroId));
        var handler = new ChangeSessionHeroCommandHandler(repository.Object, new FixedClock());

        Func<Task> action = () =>
            handler.Handle(
                new ChangeSessionHeroCommand(Guid.NewGuid(), sessionId, heroId, Guid.NewGuid()),
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task CreateSoloLobby_WhenTheHeroHasAnOpenSession_IsRefusedWithTheOngoingSessionId()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid ongoingSessionId = Guid.NewGuid();
        var repository = CreateRepository(playerId, heroId);
        repository
            .Setup(x => x.FindOpenSessionIdForHeroAsync(heroId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ongoingSessionId);
        var handler = new CreateSoloLobbyCommandHandler(repository.Object, new FixedClock());

        Func<Task> action = () =>
            handler.Handle(
                new CreateSoloLobbyCommand(playerId, heroId, null, Guid.NewGuid()),
                TestContext.Current.CancellationToken
            );

        (await action.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(ongoingSessionId);
        repository.Verify(x => x.Add(It.IsAny<GameSession>()), Times.Never);
        repository.Verify(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()), Times.Never);
    }

    [Fact]
    public async Task ChangeSessionHero_ToAHeroWithAnOpenSession_IsRefusedWithTheOngoingSessionId()
    {
        Guid playerId = Guid.NewGuid();
        Guid previousHeroId = Guid.NewGuid();
        Guid busyHeroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        Guid ongoingSessionId = Guid.NewGuid();
        var repository = CreateRepository(playerId, previousHeroId);
        repository
            .Setup(x => x.GetByIdForUpdateAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Lobby(sessionId, playerId, previousHeroId));
        repository
            .Setup(x =>
                x.GetActiveHeroForUpdateAsync(busyHeroId, playerId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new Hero
                {
                    Id = busyHeroId,
                    PlayerId = playerId,
                    Name = "Morgana",
                    ClassCode = "mage",
                    Level = 2,
                }
            );
        repository
            .Setup(x => x.FindOpenSessionIdForHeroAsync(busyHeroId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ongoingSessionId);
        var handler = new ChangeSessionHeroCommandHandler(repository.Object, new FixedClock());

        Func<Task> action = () =>
            handler.Handle(
                new ChangeSessionHeroCommand(playerId, sessionId, busyHeroId, Guid.NewGuid()),
                TestContext.Current.CancellationToken
            );

        (await action.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(ongoingSessionId);
        repository.Verify(x => x.AddMember(It.IsAny<GameSessionMember>()), Times.Never);
    }

    private static Mock<IGameSessionRepository> CreateRepository(Guid playerId, Guid heroId)
    {
        var repository = new Mock<IGameSessionRepository>();
        repository
            .Setup(x => x.GetIdempotencyKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IdempotencyKey?)null);
        repository
            .Setup(x =>
                x.GetActiveHeroForUpdateAsync(heroId, playerId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new Hero
                {
                    Id = heroId,
                    PlayerId = playerId,
                    Name = "Merlin",
                    ClassCode = "mage",
                    Level = 1,
                }
            );
        repository
            .Setup(x => x.FindOpenSessionIdForHeroAsync(heroId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid?)null);
        return repository;
    }

    private static GameSession Lobby(
        Guid sessionId,
        Guid playerId,
        Guid heroId,
        string? dungeonSeed = null
    ) =>
        new()
        {
            Id = sessionId,
            CreatorPlayerId = playerId,
            OwnerPlayerId = playerId,
            Status = GameSessionStatus.Lobby,
            Mode = "Solo",
            DungeonSeed = dungeonSeed,
            Members =
            [
                new GameSessionMember
                {
                    HeroId = heroId,
                    MemberStatus = GameSessionMemberStatus.Active,
                    Hero = new Hero
                    {
                        Id = heroId,
                        PlayerId = playerId,
                        Name = "Merlin",
                        ClassCode = "mage",
                        Level = 1,
                    },
                },
            ],
            Transitions =
            [
                new GameSessionTransition
                {
                    SourceStatus = GameSessionStatus.None,
                    TargetStatus = GameSessionStatus.Lobby,
                },
            ],
        };

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);
    }
}
