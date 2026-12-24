using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using Player.Application.Features.GameSessionUseCase.StartSession;
using Player.Application.Features.HeroUseCase.ApplyLevelUp;
using Player.Application.Features.HeroUseCase.GetCombatantSnapshot;
using Player.Application.Features.PlayerUseCase.GetPublicProfile;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

[Collection(PlayerEndpointCollection.Name)]
public sealed class DungeonProgressionIntegrationTests(PlayerEndpointFixture fixture)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FourthBossVictory_RetainsPlayedLevelAndAdvancesEachSurvivorOnce(
        bool secondAlive
    )
    {
        GameSession session = await SeedPartyAsync(3, 5);
        var run = new DungeonRun(Guid.NewGuid(), "dungeon-seed", 5);
        var dungeon = new Mock<IDungeonClient>(MockBehavior.Strict);
        dungeon
            .Setup(client =>
                client.StartRunAsync(
                    It.Is<DungeonRunStart>(start =>
                        start.SessionId == session.Id
                        && start.RequestedByPlayerId == session.CreatorPlayerId
                        && start.CreatorPlayerId == session.OwnerPlayerId
                        && start.Participants.Count == 2
                        && start.DungeonLevel == 5
                        && start.Seed == null
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(run);
        fixture.SetDungeonClient(dungeon.Object);

        GameSessionSnapshot started = await StartAsync(session);
        started.DungeonLevel.Should().Be(5);
        started.Members.Select(hero => hero.DungeonLevel).Should().BeEquivalentTo([3, 5]);

        var ended = new CloseEndedRunCommand(
            session.Id,
            run.Id,
            RunOutcome.Won,
            4,
            DateTimeOffset.UtcNow,
            session
                .Members.Where(member => secondAlive || member.Hero.DungeonLevel == 3)
                .Select(member => new DungeonParticipant(member.HeroId, member.Hero.PlayerId))
                .ToHashSet()
        );
        await Task.WhenAll(SendAsync(ended), SendAsync(ended));
        await SendAsync(ended with { Outcome = RunOutcome.Lost });

        await fixture.AssertAsync(database =>
        {
            GameSession stored = database
                .GameSessions.Include(row => row.Members)
                    .ThenInclude(member => member.Hero)
                .Single(row => row.Id == session.Id);
            stored.Status.Should().Be(GameSessionStatus.Completed);
            stored.ProgressionRecorded.Should().BeTrue();
            stored.DungeonLevel.Should().Be(5);
            stored.Members.Should().HaveCount(2);
            var facts = database
                .OutboxMessages.Where(m =>
                    m.TransactionId == run.Id
                    && m.RoutingKey == "player.dungeon-progress-recorded.v1"
                )
                .ToList()
                .Select(m => GameEventEnvelope.Parser.ParseFrom(m.Body).DungeonProgressRecorded)
                .ToList();
            facts.Should().HaveCount(2);
            AssertMember(3, 4);
            AssertMember(5, secondAlive ? 6 : 5);

            void AssertMember(int initial, int expected)
            {
                GameSessionMember member = stored.Members.Single(row =>
                    row.DungeonLevelAtStart == initial
                );
                var fact = facts.Single(p => p.HeroId == member.HeroId.ToString("D"));
                fact.GameSessionId.Should().Be(session.Id.ToString("D"));
                fact.RunId.Should().Be(run.Id.ToString("D"));
                fact.PlayerId.Should().Be(member.Hero.PlayerId.ToString("D"));
                fact.DungeonLevelBefore.Should().Be((uint)initial);
                fact.DungeonLevelAfter.Should().Be((uint)expected);
                fact.HasEligible.Should().BeTrue();
                fact.Eligible.Should().Be(expected != initial);
                fact.Reason.Should().Be(expected == initial ? "not_winner" : "victory");
                member.DungeonRunId.Should().Be(run.Id);
                member.DungeonLevelAfter.Should().Be(expected);
                member.Hero.DungeonLevel.Should().Be(expected);
                member.Hero.Level.Should().Be(1);
            }
        });
    }

    [Fact]
    public async Task Departures_IncludeDeletedHeroesAndExcludeReleaseAtSessionClose()
    {
        GameSession session = await SeedPartyAsync(3, 5);
        Guid runId = Guid.NewGuid();
        Guid departedHeroId = session.Members.First().HeroId;
        DateTimeOffset departure = DateTimeOffset.UnixEpoch;
        string path = $"/internal/game-sessions/{session.Id}/runs/{runId}/departures";
        CancellationToken token = TestContext.Current.CancellationToken;
        using HttpClient client = fixture.HttpClient;
        client.DefaultRequestHeaders.Remove("X-User-Id");
        using HttpResponseMessage unknown = await client.GetAsync(path, token);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Sessions predating the migration have a run ID only on the session.
        await fixture.SeedAsync(async db =>
        {
            GameSession stored = await db.GameSessions.SingleAsync(
                row => row.Id == session.Id,
                token
            );
            stored.DungeonRunId = runId;
            stored.Status = GameSessionStatus.Active;
        });
        (await client.GetFromJsonAsync<Dictionary<Guid, DateTimeOffset>>(path, token))
            .Should()
            .BeEmpty();

        await fixture.SeedAsync(async db =>
        {
            GameSessionMember member = await db
                .GameSessionMembers.Include(row => row.Hero)
                .SingleAsync(
                    row => row.SessionId == session.Id && row.HeroId == departedHeroId,
                    token
                );
            member.LeftAt = departure;
            member.MemberStatus = GameSessionMemberStatus.Left;
        });
        (await client.GetFromJsonAsync<Dictionary<Guid, DateTimeOffset>>(path, token))
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(new KeyValuePair<Guid, DateTimeOffset>(departedHeroId, departure));

        await SendAsync(
            new CloseEndedRunCommand(
                session.Id,
                runId,
                RunOutcome.Lost,
                1,
                departure.AddMinutes(2),
                new HashSet<DungeonParticipant>()
            )
        );
        await fixture.SeedAsync(async db =>
        {
            Hero hero = await db.Heroes.SingleAsync(row => row.Id == departedHeroId, token);
            hero.IsDeleted = true;
        });
        (await client.GetFromJsonAsync<Dictionary<Guid, DateTimeOffset>>(path, token))
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(new KeyValuePair<Guid, DateTimeOffset>(departedHeroId, departure));
    }

    [Fact]
    public async Task PartySpreadOverTwo_IsRefusedBeforeCreatingTheRun()
    {
        GameSession session = await SeedPartyAsync(3, 6);
        var dungeon = new Mock<IDungeonClient>(MockBehavior.Strict);
        fixture.SetDungeonClient(dungeon.Object);

        Func<Task> start = () => StartAsync(session);
        await start.Should().ThrowAsync<ConflictException>();
        dungeon.VerifyNoOtherCalls();
        await fixture.AssertAsync(database =>
            database
                .GameSessions.Single(row => row.Id == session.Id)
                .Status.Should()
                .Be(GameSessionStatus.Lobby)
        );
    }

    [Fact]
    public async Task LevelUp_ConcurrentAndReplayedEventsCannotDowngradeHeroOrChangeDungeonLevel()
    {
        GameSession session = await SeedPartyAsync(3, 5);
        Hero hero = session.Members.First().Hero;
        var levelUp = new ApplyLevelUpCommand(hero.PlayerId, hero.Id, 4);
        await Task.WhenAll(SendAsync(levelUp), SendAsync(levelUp with { NewLevel = 2 }));
        await SendAsync(levelUp);
        await SendAsync(levelUp with { NewLevel = 3 });
        await SendAsync(levelUp with { NewLevel = 8, PlayerId = Guid.NewGuid() });

        await fixture.InScopeAsync(async services =>
        {
            ISender sender = services.GetRequiredService<ISender>();
            CombatantSnapshot? snapshot = await sender.Send(new GetCombatantSnapshotQuery(hero.Id));
            snapshot!.Level.Should().Be(4);
            PublicProfile? profile = await sender.Send(GetPublicProfileQuery.ById(hero.PlayerId));
            profile!.Heroes.Single().Level.Should().Be(4);
            profile.NewGamePlusLevel.Should().Be(9);
            return 0;
        });
        await fixture.AssertAsync(database =>
            database.Heroes.Single(row => row.Id == hero.Id).DungeonLevel.Should().Be(3)
        );
    }

    private Task<GameSessionSnapshot> StartAsync(GameSession session) =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send<GameSessionSnapshot>(
                    new StartSessionCommand(session.CreatorPlayerId, session.Id, Guid.NewGuid()),
                    TestContext.Current.CancellationToken
                )
        );

    private Task<int> SendAsync(IRequest command) =>
        fixture.InScopeAsync(async services =>
        {
            await services
                .GetRequiredService<ISender>()
                .Send(command, TestContext.Current.CancellationToken);
            return 0;
        });

    private async Task<GameSession> SeedPartyAsync(int first, int second)
    {
        HeroClass heroClass = new() { Code = $"party-{Guid.NewGuid():N}", Label = "Mage" };
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            Status = GameSessionStatus.Lobby,
            Mode = "Party",
        };
        foreach (int dungeonLevel in new[] { first, second })
        {
            PlayerEntity owner = new()
            {
                Id = Guid.NewGuid(),
                DisplayName = "Player",
                AccountStatus = "Active",
                NewGamePlusLevel = 9,
            };
            Hero hero = new()
            {
                Id = Guid.NewGuid(),
                PlayerId = owner.Id,
                Player = owner,
                HeroClass = heroClass,
                Name = "Merlin",
                Level = 1,
                DungeonLevel = dungeonLevel,
            };
            session.Members.Add(
                new GameSessionMember
                {
                    HeroId = hero.Id,
                    Hero = hero,
                    MemberStatus = GameSessionMemberStatus.Active,
                    IsReady = true,
                }
            );
        }
        session.CreatorPlayerId = session.Members.First().Hero.PlayerId;
        session.OwnerPlayerId = session.CreatorPlayerId;
        await fixture.SeedAsync(database =>
        {
            database.GameSessions.Add(session);
            return Task.CompletedTask;
        });
        return session;
    }
}
