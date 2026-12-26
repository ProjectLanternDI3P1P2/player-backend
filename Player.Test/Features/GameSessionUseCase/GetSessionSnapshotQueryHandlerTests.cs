using FluentAssertions;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.GetSessionSnapshot;
using Player.Application.Features.HeroUseCase;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class GetSessionSnapshotQueryHandlerTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_AnOpenSession_ReturnsItsStateHeroesDungeonReferenceAndTimestamps()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid runId = Guid.NewGuid();
        GameSession session = SessionOf(playerId, heroId, GameSessionStatus.Paused);
        session.DungeonRunId = runId;
        session.DungeonSeed = "A1B2C3D4E5F6G";
        session.StartedAt = CreatedAt.AddMinutes(5);
        session.LastActiveAt = CreatedAt.AddMinutes(30);
        var handler = new GetSessionSnapshotQueryHandler(RepositoryReturning(session).Object);

        GameSessionSnapshot snapshot = await handler.Handle(
            new GetSessionSnapshotQuery(playerId, session.Id),
            TestContext.Current.CancellationToken
        );

        snapshot.SessionId.Should().Be(session.Id);
        snapshot.State.Should().Be("Paused");
        snapshot
            .Members.Should()
            .ContainSingle(member => member.Id == heroId)
            .Which.Appearance.Should()
            .Be(HeroAppearance.From(session.Members.Single().Hero));
        snapshot.DungeonRunId.Should().Be(runId);
        snapshot.DungeonSeed.Should().Be("A1B2C3D4E5F6G");
        snapshot.CreatedAt.Should().Be(CreatedAt);
        snapshot.StartedAt.Should().Be(CreatedAt.AddMinutes(5));
        snapshot.LastActiveAt.Should().Be(CreatedAt.AddMinutes(30));
        snapshot.EndedAt.Should().BeNull();
        snapshot.FailureReason.Should().BeNull();
    }

    [Theory]
    [InlineData(GameSessionStatus.Completed, "DungeonWon")]
    [InlineData(GameSessionStatus.Defeated, "HeroesDefeated")]
    [InlineData(GameSessionStatus.Abandoned, "PlayerAbandoned")]
    [InlineData(GameSessionStatus.Failed, "DungeonUnavailable")]
    public async Task Handle_ATerminatedSession_ReturnsTheReasonAndTheEndDate(
        GameSessionStatus status,
        string reason
    )
    {
        Guid playerId = Guid.NewGuid();
        GameSession session = SessionOf(playerId, Guid.NewGuid(), status);
        session.TerminationReason = reason;
        session.EndedAt = CreatedAt.AddHours(1);
        var handler = new GetSessionSnapshotQueryHandler(RepositoryReturning(session).Object);

        GameSessionSnapshot snapshot = await handler.Handle(
            new GetSessionSnapshotQuery(playerId, session.Id),
            TestContext.Current.CancellationToken
        );

        snapshot.State.Should().Be(status.ToString());
        snapshot.FailureReason.Should().Be(reason);
        snapshot.EndedAt.Should().Be(CreatedAt.AddHours(1));
    }

    [Fact]
    public async Task Handle_WhenThePlayerIsNotAParticipant_IsRefused()
    {
        GameSession session = SessionOf(Guid.NewGuid(), Guid.NewGuid(), GameSessionStatus.Active);
        var handler = new GetSessionSnapshotQueryHandler(RepositoryReturning(session).Object);

        Func<Task> action = () =>
            handler.Handle(
                new GetSessionSnapshotQuery(Guid.NewGuid(), session.Id),
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Handle_WhenTheSessionDoesNotExist_ThrowsNotFound()
    {
        var repository = new Mock<IGameSessionRepository>();
        repository
            .Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GameSession?)null);
        var handler = new GetSessionSnapshotQueryHandler(repository.Object);

        Func<Task> action = () =>
            handler.Handle(
                new GetSessionSnapshotQuery(Guid.NewGuid(), Guid.NewGuid()),
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<KeyNotFoundException>();
    }

    private static Mock<IGameSessionRepository> RepositoryReturning(GameSession session)
    {
        var repository = new Mock<IGameSessionRepository>();
        repository
            .Setup(x => x.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        return repository;
    }

    private static GameSession SessionOf(Guid playerId, Guid heroId, GameSessionStatus status) =>
        new()
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = playerId,
            OwnerPlayerId = playerId,
            Status = status,
            Mode = "Solo",
            CreatedAt = CreatedAt,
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
        };
}
