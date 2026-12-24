using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.ChangeSessionHero;
using Player.Application.Features.GameSessionUseCase.JoinLobby;
using Player.Application.Features.GameSessionUseCase.LeaveLobby;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Features.MatchmakingUseCase.CancelMatchmaking;
using Player.Application.Features.MatchmakingUseCase.FormMatchmakingGroups;
using Player.Application.Features.MatchmakingUseCase.StartMatchmaking;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Test.Features;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

/// <summary>The lobby rules against a real database: the lock, the limit and the unique index.</summary>
[Collection(PlayerEndpointCollection.Name)]
public sealed class MultiplayerLobbyIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task TwoPlayersTakingTheLastSeat_OnlyOneGetsIt()
    {
        GameSession lobby = await SeedLobbyAsync(members: 3);
        Hero first = await SeedFreeHeroAsync();
        Hero second = await SeedFreeHeroAsync();

        Task<Outcome>[] attempts =
        [
            JoinAsync(first, lobby.InviteCode!),
            JoinAsync(second, lobby.InviteCode!),
        ];
        Outcome[] outcomes = await Task.WhenAll(attempts);

        outcomes.Count(outcome => outcome.Joined).Should().Be(1);
        outcomes.Single(outcome => !outcome.Joined).Error.Should().BeOfType<ConflictException>();
        await fixture.AssertAsync(database =>
            database
                .GameSessionMembers.Count(member =>
                    member.SessionId == lobby.Id
                    && member.MemberStatus == GameSessionMemberStatus.Active
                )
                .Should()
                .Be(GameSession.MaxMembers)
        );
    }

    [Fact]
    public async Task AHeroThatLeftAndComesBack_KeepsASingleRow()
    {
        GameSession lobby = await SeedLobbyAsync(members: 2);
        GameSessionMember leaver = lobby.Members.Last();
        Guid leaverPlayer = leaver.Hero.PlayerId;

        await fixture.InScopeAsync(async services =>
        {
            await services
                .GetRequiredService<ISender>()
                .Send<GameSessionSnapshot>(
                    new LeaveLobbyCommand(leaverPlayer, lobby.Id, Guid.NewGuid()),
                    TestContext.Current.CancellationToken
                );
            return 0;
        });
        Outcome back = await JoinAsync(leaver.Hero, lobby.InviteCode!);

        back.Joined.Should().BeTrue(back.Error?.ToString());
        await fixture.AssertAsync(database =>
        {
            database
                .GameSessionMembers.Count(member => member.SessionId == lobby.Id)
                .Should()
                .Be(2);
            database
                .GameSessionMembers.Single(member => member.HeroId == leaver.HeroId)
                .MemberStatus.Should()
                .Be(GameSessionMemberStatus.Active);
        });
    }

    [Fact]
    public async Task FourSearchingPlayers_BecomeOneLobbyAndASecondPassFindsNothingMore()
    {
        Hero[] heroes =
        [
            .. await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SeedFreeHeroAsync())),
        ];
        foreach (Hero hero in heroes)
        {
            await fixture.InScopeAsync(async services =>
            {
                await services
                    .GetRequiredService<ISender>()
                    .Send<MatchmakingStatus>(
                        new StartMatchmakingCommand(hero.PlayerId, hero.Id),
                        TestContext.Current.CancellationToken
                    );
                return 0;
            });
        }

        IReadOnlyList<FormedMatch> first = await FormAsync();
        IReadOnlyList<FormedMatch> second = await FormAsync();

        FormedMatch match = first.Single(found => found.PlayerIds.Contains(heroes[0].PlayerId));
        match.PlayerIds.Should().BeEquivalentTo(heroes.Select(hero => hero.PlayerId));
        second.Should().NotContain(found => found.SessionId == match.SessionId);
        await fixture.AssertAsync(database =>
        {
            GameSession lobby = database
                .GameSessions.Include(session => session.Members)
                .Single(session => session.Id == match.SessionId);
            lobby.Status.Should().Be(GameSessionStatus.Lobby);
            lobby.Members.Should().HaveCount(4);
            lobby.MatchmakingGroupId.Should().NotBeNull();
            database
                .MatchmakingQueueEntries.Where(entry => entry.GroupId == lobby.MatchmakingGroupId)
                .Should()
                .OnlyContain(entry => entry.Status == MatchmakingQueueStatus.Matched);
        });
    }

    [Fact]
    public async Task TwoPassesAtOnce_FormTheGroupOnlyOnce()
    {
        Hero[] heroes =
        [
            .. await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SeedFreeHeroAsync())),
        ];
        foreach (Hero hero in heroes)
        {
            await fixture.InScopeAsync(async services =>
            {
                await services
                    .GetRequiredService<ISender>()
                    .Send<MatchmakingStatus>(
                        new StartMatchmakingCommand(hero.PlayerId, hero.Id),
                        TestContext.Current.CancellationToken
                    );
                return 0;
            });
        }

        IReadOnlyList<FormedMatch>[] passes = await Task.WhenAll(FormAsync(), FormAsync());

        passes
            .SelectMany(matches => matches)
            .Count(found => found.PlayerIds.Contains(heroes[0].PlayerId))
            .Should()
            .Be(1);
        await fixture.AssertAsync(database =>
            database
                .GameSessionMembers.Count(member =>
                    member.HeroId == heroes[0].Id
                    && member.MemberStatus == GameSessionMemberStatus.Active
                )
                .Should()
                .Be(1)
        );
    }

    [Fact]
    public async Task ReplayedSelectionAndFinalDeparture_PersistOneChangeAndOneEmptyClosure()
    {
        GameSession lobby = await SeedLobbyAsync(1);
        var previous = lobby.Members.Single().Hero;
        var replacement = new Hero
        {
            Id = Guid.NewGuid(),
            PlayerId = previous.PlayerId,
            ClassCode = previous.ClassCode,
            Name = "Second",
            Level = 1,
            DungeonLevel = 1,
        };
        await fixture.SeedAsync(database =>
        {
            database.Heroes.Add(replacement);
            return Task.CompletedTask;
        });
        var change = new ChangeSessionHeroCommand(
            previous.PlayerId,
            lobby.Id,
            replacement.Id,
            Guid.NewGuid()
        );
        var leave = new LeaveLobbyCommand(previous.PlayerId, lobby.Id, Guid.NewGuid());
        Task<GameSessionSnapshot> Send(IRequest<GameSessionSnapshot> command) =>
            fixture.InScopeAsync(services =>
                services
                    .GetRequiredService<ISender>()
                    .Send(command, TestContext.Current.CancellationToken)
            );

        await Send(change);
        (await Send(change)).AlreadyExists.Should().BeTrue();
        await Send(leave);
        (await Send(leave)).AlreadyExists.Should().BeTrue();

        await fixture.AssertAsync(database =>
        {
            var transitions = database
                .GameSessionTransitions.Where(t => t.SessionId == lobby.Id)
                .Select(t => t.Id);
            var events = database
                .OutboxMessages.Where(m => transitions.Contains(m.TransactionId))
                .ToList();
            events
                .Should()
                .HaveCount(3, "a selection, a departure and a closure share the same session");
            var changed = ContextEvents.Read(
                events.Single(m => m.RoutingKey == "player.lobby-hero-changed.v1"),
                "P15",
                lobby.Id
            );
            changed.GetProperty("previous_hero_id").GetGuid().Should().Be(previous.Id);
            changed.GetProperty("hero_id").GetGuid().Should().Be(replacement.Id);
            var closed = ContextEvents.Read(
                events.Single(m => m.RoutingKey == "player.lobby-closed.v1"),
                "P08",
                lobby.Id
            );
            closed.GetProperty("participants").GetArrayLength().Should().Be(0);
            closed
                .GetProperty("transition_seq")
                .GetInt64()
                .Should()
                .BeGreaterThan(changed.GetProperty("transition_seq").GetInt64());
        });
    }

    [Fact]
    public async Task ConcurrentCancellationAndExpiry_PersistASingleConsistentResolution()
    {
        Hero hero = await SeedFreeHeroAsync();
        var ticket = new MatchmakingQueueEntry
        {
            Id = Guid.NewGuid(),
            PlayerId = hero.PlayerId,
            HeroId = hero.Id,
            Status = MatchmakingQueueStatus.Waiting,
            RankAtEntry = 0,
            EnteredAt = DateTimeOffset.UtcNow.AddHours(-1),
        };
        await fixture.SeedAsync(database =>
        {
            database.MatchmakingQueueEntries.Add(ticket);
            return Task.CompletedTask;
        });
        Task<MatchmakingStatus> Cancel() =>
            fixture.InScopeAsync(services =>
                services
                    .GetRequiredService<ISender>()
                    .Send<MatchmakingStatus>(
                        new CancelMatchmakingCommand(hero.PlayerId),
                        TestContext.Current.CancellationToken
                    )
            );

        await Task.WhenAll(Cancel(), FormAsync(), Cancel());
        await Cancel();

        await fixture.AssertAsync(database =>
        {
            var persisted = database.MatchmakingQueueEntries.Single(t => t.Id == ticket.Id);
            persisted
                .Status.Should()
                .BeOneOf(MatchmakingQueueStatus.Expired, MatchmakingQueueStatus.Cancelled);
            var message = database.OutboxMessages.Single(m => m.TransactionId == ticket.Id);
            var row = ContextEvents.Read(message, "P11", ticket.Id);
            row.GetProperty("queue_entry_id").GetGuid().Should().Be(ticket.Id);
            row.GetProperty("rank_at_entry").GetInt32().Should().Be(0);
            row.GetProperty("outcome").GetString().Should().Be(persisted.Status.ToLowerInvariant());
        });
    }

    private Task<IReadOnlyList<FormedMatch>> FormAsync() =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send<IReadOnlyList<FormedMatch>>(
                    new FormMatchmakingGroupsCommand(),
                    TestContext.Current.CancellationToken
                )
        );

    private Task<Outcome> JoinAsync(Hero hero, string code) =>
        fixture.InScopeAsync(async services =>
        {
            try
            {
                await services
                    .GetRequiredService<ISender>()
                    .Send<GameSessionSnapshot>(
                        new JoinLobbyCommand(hero.PlayerId, code, hero.Id, Guid.NewGuid()),
                        TestContext.Current.CancellationToken
                    );
                return new Outcome(true, null);
            }
            catch (Exception exception)
            {
                return new Outcome(false, exception);
            }
        });

    private async Task<GameSession> SeedLobbyAsync(int members)
    {
        HeroClass heroClass = new() { Code = $"lobby-{Guid.NewGuid():N}", Label = "Mage" };
        PlayerEntity firstPlayer = NewPlayer();
        var lobby = new GameSession
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = firstPlayer.Id,
            OwnerPlayerId = firstPlayer.Id,
            InviteCode = InviteCode.New(),
            Status = GameSessionStatus.Lobby,
            Mode = "Solo",
        };
        for (int index = 0; index < members; index++)
        {
            PlayerEntity player = index == 0 ? firstPlayer : NewPlayer();
            Hero hero = NewHero(player, heroClass);
            lobby.Members.Add(
                new GameSessionMember
                {
                    HeroId = hero.Id,
                    Hero = hero,
                    MemberStatus = GameSessionMemberStatus.Active,
                    JoinedAt = DateTimeOffset.UtcNow.AddMinutes(index),
                }
            );
        }

        await fixture.SeedAsync(database =>
        {
            database.GameSessions.Add(lobby);
            return Task.CompletedTask;
        });
        return lobby;
    }

    private async Task<Hero> SeedFreeHeroAsync()
    {
        HeroClass heroClass = new() { Code = $"free-{Guid.NewGuid():N}", Label = "Mage" };
        Hero hero = NewHero(NewPlayer(), heroClass);
        await fixture.SeedAsync(database =>
        {
            database.Heroes.Add(hero);
            return Task.CompletedTask;
        });
        return hero;
    }

    private static PlayerEntity NewPlayer() =>
        new()
        {
            Id = Guid.NewGuid(),
            DisplayName = "Player",
            AccountStatus = "Active",
        };

    private static Hero NewHero(PlayerEntity player, HeroClass heroClass) =>
        new()
        {
            Id = Guid.NewGuid(),
            PlayerId = player.Id,
            Player = player,
            HeroClass = heroClass,
            ClassCode = heroClass.Code,
            Name = "Merlin",
            Level = 1,
            DungeonLevel = 1,
        };

    private sealed record Outcome(bool Joined, Exception? Error);
}
