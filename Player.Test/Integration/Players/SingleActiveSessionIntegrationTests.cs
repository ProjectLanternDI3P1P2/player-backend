using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Npgsql;
using Player.Application.Abstractions;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.AbandonSession;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Application.Ports;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Services;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Persistence.Configurations;
using Player.Infrastructure.Persistence.Repositories;
using Player.Infrastructure.PipelineBehavior;

namespace Player.Test.Integration.Players;

/// <summary>A hero takes part in a single active session, proven against PostgreSQL.</summary>
[Collection(PlayerEndpointCollection.Name)]
public sealed class SingleActiveSessionIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task CreateSoloLobby_WhenTheHeroIsAlreadyInASession_IsRefusedWithTheOngoingSessionId()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("single-session");
        GameSessionSnapshot first = await fixture.CreateLobbyAsync(playerId, heroId);

        Func<Task> secondStart = () => fixture.CreateLobbyAsync(playerId, heroId);

        (await secondStart.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(first.SessionId);
    }

    [Fact]
    public async Task CreateSoloLobby_WithConcurrentRequestsForTheSameHero_CreatesExactlyOneSession()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("single-session");

        CreateLobbyOutcome[] outcomes = await Task.WhenAll(
            Enumerable
                .Range(0, 8)
                .Select(_ => Task.Run(() => TryCreateLobbyAsync(playerId, heroId)))
        );

        CreateLobbyOutcome[] created = outcomes
            .Where(outcome => outcome.Snapshot is not null)
            .ToArray();
        created.Should().ContainSingle();
        outcomes
            .Where(outcome => outcome.Snapshot is null)
            .Select(outcome => outcome.Failure)
            .Should()
            .AllSatisfy(failure =>
                failure
                    .Should()
                    .BeOfType<HeroAlreadyInSessionException>()
                    .Which.ActiveSessionId.Should()
                    .Be(created[0].Snapshot!.SessionId)
            );
        await fixture.AssertAsync(context =>
            context
                .GameSessionMembers.Count(member =>
                    member.HeroId == heroId && member.MemberStatus == GameSessionMemberStatus.Active
                )
                .Should()
                .Be(1)
        );
    }

    [Fact]
    public async Task Database_WhenAHeroBecomesActiveInASecondSession_RejectsItWithTheUniqueConstraint()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("single-session");
        await fixture.CreateLobbyAsync(playerId, heroId);

        Func<Task> action = () =>
            fixture.InScopeAsync(async services =>
            {
                PlayerDbContext context = services.GetRequiredService<PlayerDbContext>();
                context.GameSessions.Add(OpenSessionWithActiveHero(playerId, heroId));
                await context.SaveChangesAsync();
                return 0;
            });

        DbUpdateException exception = (await action.Should().ThrowAsync<DbUpdateException>()).Which;
        exception
            .InnerException.Should()
            .BeOfType<PostgresException>()
            .Which.ConstraintName.Should()
            .Be(GameSessionMemberConfiguration.ActiveHeroIndexName);
    }

    [Fact]
    public async Task CommandTransaction_WhenTheConstraintIsViolated_ReportsTheOngoingSession()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("single-session");
        GameSessionSnapshot first = await fixture.CreateLobbyAsync(playerId, heroId);

        Func<Task> action = () =>
            fixture.InScopeAsync(async services =>
            {
                PlayerDbContext context = services.GetRequiredService<PlayerDbContext>();
                var behavior = new CommandTransactionBehavior<RaceCommand, Unit>(context);
                return await behavior.Handle(
                    new RaceCommand(),
                    _ =>
                    {
                        context.GameSessions.Add(OpenSessionWithActiveHero(playerId, heroId));
                        return Task.FromResult(Unit.Value);
                    },
                    CancellationToken.None
                );
            });

        (await action.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(first.SessionId);
    }

    [Theory]
    [InlineData(GameSessionStatus.Completed, "Victory")]
    [InlineData(GameSessionStatus.Defeated, "Defeat")]
    [InlineData(GameSessionStatus.Abandoned, "PlayerAbandoned")]
    [InlineData(GameSessionStatus.Failed, "DungeonFailure")]
    public async Task CreateSoloLobby_AfterTheSessionReachedATerminalState_AcceptsTheHeroAgain(
        GameSessionStatus terminalStatus,
        string cause
    )
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("single-session");
        GameSessionSnapshot first = await fixture.CreateLobbyAsync(playerId, heroId);
        await fixture.InScopeAsync(async services =>
        {
            PlayerDbContext context = services.GetRequiredService<PlayerDbContext>();
            GameSession session = await context
                .GameSessions.Include(x => x.Members)
                .SingleAsync(x => x.Id == first.SessionId);
            // A run that was started: victory, defeat and failure only end an active session.
            session.Status = GameSessionStatus.Active;
            GameSessionTermination.Close(
                new GameSessionRepository(context),
                session,
                terminalStatus,
                cause,
                "system",
                DateTimeOffset.UtcNow
            );
            await context.SaveChangesAsync();
            return 0;
        });

        GameSessionSnapshot second = await fixture.CreateLobbyAsync(playerId, heroId);

        second.SessionId.Should().NotBe(first.SessionId);
    }

    [Fact]
    public async Task CreateSoloLobby_AfterConfirmedAbandonment_AcceptsTheSameHeroWithoutTheEndEvent()
    {
        (Guid playerId, Guid heroId) = await fixture.SeedHeroAsync("abandon-run");
        GameSessionSnapshot first = await fixture.CreateLobbyAsync(playerId, heroId);
        Guid runId = Guid.NewGuid();
        await fixture.InScopeAsync(async services =>
        {
            var context = services.GetRequiredService<PlayerDbContext>();
            GameSession session = await context.GameSessions.SingleAsync(x =>
                x.Id == first.SessionId
            );
            session.Status = GameSessionStatus.Active;
            session.DungeonRunId = runId;
            await context.SaveChangesAsync();
            return 0;
        });
        var dungeon = new Mock<IDungeonRunAbandoner>();
        dungeon
            .Setup(x => x.AbandonRunAsync(first.SessionId, runId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        GameSessionSnapshot abandoned = await fixture.InScopeAsync(async services =>
        {
            var context = services.GetRequiredService<PlayerDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();
            var handler = new AbandonSessionCommandHandler(
                new GameSessionRepository(context),
                dungeon.Object,
                services.GetRequiredService<IClock>()
            );
            var snapshot = await handler.Handle(
                new AbandonSessionCommand(playerId, first.SessionId),
                TestContext.Current.CancellationToken
            );
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return snapshot;
        });

        abandoned.State.Should().Be("Abandoned");
        GameSessionSnapshot next = await fixture.CreateLobbyAsync(playerId, heroId);
        next.SessionId.Should().NotBe(first.SessionId);
    }

    private static GameSession OpenSessionWithActiveHero(Guid playerId, Guid heroId) =>
        new()
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = playerId,
            Status = GameSessionStatus.Lobby,
            Mode = "Solo",
            Members =
            [
                new GameSessionMember
                {
                    HeroId = heroId,
                    MemberStatus = GameSessionMemberStatus.Active,
                    JoinedAt = DateTimeOffset.UtcNow,
                },
            ],
        };

    private async Task<CreateLobbyOutcome> TryCreateLobbyAsync(Guid playerId, Guid heroId)
    {
        try
        {
            return new CreateLobbyOutcome(await fixture.CreateLobbyAsync(playerId, heroId), null);
        }
        catch (Exception exception)
        {
            return new CreateLobbyOutcome(null, exception);
        }
    }

    private sealed record CreateLobbyOutcome(GameSessionSnapshot? Snapshot, Exception? Failure);

    private sealed record RaceCommand : ICommand;
}
