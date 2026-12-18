using FluentAssertions;
using Player.Domain.Services;

namespace Player.Test.Domain.Services;

public sealed class MatchmakingPlannerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private readonly MatchmakingRules _rules = new();

    [Fact]
    public void Plan_FourPlayersOfTheSameRank_FormOneGroupAtOnce()
    {
        MatchmakingTicket[] waiting =
        [
            .. Enumerable.Range(0, 4).Select(i => Ticket(rank: 3, waited: i)),
        ];

        IReadOnlyList<IReadOnlyList<Guid>> groups = MatchmakingPlanner.Plan(waiting, Now, _rules);

        groups.Should().ContainSingle().Which.Should().HaveCount(4);
    }

    [Fact]
    public void Plan_TheLongestWaitingPlayerComesFirstAndOwnsTheLobby()
    {
        MatchmakingTicket oldest = Ticket(rank: 3, waited: 20);
        MatchmakingTicket[] waiting =
        [
            Ticket(rank: 3, waited: 1),
            oldest,
            Ticket(rank: 3, waited: 5),
            Ticket(rank: 3, waited: 2),
        ];

        IReadOnlyList<Guid> group = MatchmakingPlanner.Plan(waiting, Now, _rules).Single();

        group[0].Should().Be(oldest.EntryId);
    }

    [Fact]
    public void Plan_NeverMoreThanTheTargetSize()
    {
        MatchmakingTicket[] waiting =
        [
            .. Enumerable.Range(0, 9).Select(i => Ticket(rank: 2, waited: i)),
        ];

        IReadOnlyList<IReadOnlyList<Guid>> groups = MatchmakingPlanner.Plan(waiting, Now, _rules);

        groups.Should().OnlyContain(group => group.Count <= 4);
        groups.SelectMany(group => group).Should().OnlyHaveUniqueItems();
        groups.Select(group => group.Count).Should().Equal(4, 4);
    }

    [Fact]
    public void Plan_TwoPlayersJustArrived_WaitForMoreBeforeFormingASmallGroup()
    {
        MatchmakingTicket[] waiting = [Ticket(rank: 3, waited: 3), Ticket(rank: 3, waited: 2)];

        MatchmakingPlanner.Plan(waiting, Now, _rules).Should().BeEmpty();
    }

    [Fact]
    public void Plan_TwoPlayersAfterTheDelay_FormASmallGroup()
    {
        MatchmakingTicket[] waiting = [Ticket(rank: 3, waited: 31), Ticket(rank: 3, waited: 2)];

        MatchmakingPlanner
            .Plan(waiting, Now, _rules)
            .Should()
            .ContainSingle()
            .Which.Should()
            .HaveCount(2);
    }

    [Fact]
    public void Plan_ALonePlayerNeverFormsAGroup()
    {
        MatchmakingPlanner.Plan([Ticket(rank: 3, waited: 600)], Now, _rules).Should().BeEmpty();
    }

    [Fact]
    public void Plan_RanksTooFarApart_AreNotMatchedAtFirst()
    {
        // Ranks are percentiles: 40 and 10 are thirty points apart, the gap starts at five.
        MatchmakingTicket[] waiting = [Ticket(rank: 10, waited: 5), Ticket(rank: 40, waited: 4)];

        MatchmakingPlanner
            .Plan(waiting, Now, new MatchmakingRules { PartialGroupAfterSeconds = 0 })
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void Plan_TheAcceptedGapWidensWithTheWait()
    {
        var rules = new MatchmakingRules { PartialGroupAfterSeconds = 0 };
        MatchmakingTicket[] waiting = [Ticket(rank: 10, waited: 25), Ticket(rank: 25, waited: 4)];

        // 25 s at five points per 10 s: the gap is 15, enough for ranks 10 and 25.
        MatchmakingPlanner.Plan(waiting, Now, rules).Should().ContainSingle();
    }

    [Fact]
    public void Plan_ANewHeroAndAVeteran_MeetOnlyOnceTheGapHasGrownAllTheWay()
    {
        var rules = new MatchmakingRules { PartialGroupAfterSeconds = 0 };
        MatchmakingTicket[] early = [Ticket(rank: 0, waited: 40), Ticket(rank: 100, waited: 3)];
        MatchmakingTicket[] never = [Ticket(rank: 0, waited: 3000), Ticket(rank: 100, waited: 5)];

        // The gap stops at its cap: the best and the unranked never share a group.
        MatchmakingPlanner.Plan(early, Now, rules).Should().BeEmpty();
        MatchmakingPlanner.Plan(never, Now, rules).Should().BeEmpty();
    }

    [Fact]
    public void Plan_TheGapNeverPassesItsCap()
    {
        MatchmakingPlanner
            .AcceptedGap(TimeSpan.FromHours(1), _rules)
            .Should()
            .Be(_rules.MaxRankGap);
        MatchmakingPlanner.AcceptedGap(TimeSpan.Zero, _rules).Should().Be(_rules.InitialRankGap);
    }

    [Fact]
    public void Plan_HeroesMoreThanTwoDungeonLevelsApart_NeverShareAGroup()
    {
        var rules = new MatchmakingRules
        {
            PartialGroupAfterSeconds = 0,
            MaxRankGap = 99,
            InitialRankGap = 99,
        };
        MatchmakingTicket[] waiting =
        [
            Ticket(rank: 1, waited: 60, dungeonLevel: 1),
            Ticket(rank: 1, waited: 50, dungeonLevel: 4),
        ];

        MatchmakingPlanner.Plan(waiting, Now, rules).Should().BeEmpty();
    }

    [Fact]
    public void Plan_TheSamePlayerTwice_IsNotAGroup()
    {
        Guid player = Guid.NewGuid();
        MatchmakingTicket[] waiting =
        [
            Ticket(rank: 3, waited: 60, player: player),
            Ticket(rank: 3, waited: 50, player: player),
        ];

        MatchmakingPlanner.Plan(waiting, Now, _rules).Should().BeEmpty();
    }

    [Fact]
    public void Plan_PicksTheClosestRanksFirst()
    {
        var rules = new MatchmakingRules { InitialRankGap = 2, MaxRankGap = 2 };
        MatchmakingTicket seed = Ticket(rank: 5, waited: 60);
        MatchmakingTicket near = Ticket(rank: 5, waited: 1);
        MatchmakingTicket near2 = Ticket(rank: 6, waited: 1);
        MatchmakingTicket near3 = Ticket(rank: 4, waited: 1);
        MatchmakingTicket far = Ticket(rank: 7, waited: 59);

        IReadOnlyList<Guid> group = MatchmakingPlanner
            .Plan([seed, far, near, near2, near3], Now, rules)
            .Single();

        group.Should().BeEquivalentTo([seed.EntryId, near.EntryId, near2.EntryId, near3.EntryId]);
    }

    [Fact]
    public void Plan_TwoClustersOfRank_FormTheirOwnGroups()
    {
        var rules = new MatchmakingRules();
        MatchmakingTicket[] low =
        [
            .. Enumerable.Range(0, 4).Select(i => Ticket(rank: 1, waited: 10 + i)),
        ];
        MatchmakingTicket[] high =
        [
            .. Enumerable.Range(0, 4).Select(i => Ticket(rank: 9, waited: 10 + i, dungeonLevel: 3)),
        ];

        IReadOnlyList<IReadOnlyList<Guid>> groups = MatchmakingPlanner.Plan(
            [.. low, .. high],
            Now,
            rules
        );

        groups.Should().HaveCount(2);
        groups
            .Select(group =>
                group
                    .Select(id => (low.Concat(high)).Single(t => t.EntryId == id).Rank)
                    .Distinct()
                    .Count()
            )
            .Should()
            .OnlyContain(distinctRanks => distinctRanks == 1);
    }

    private static MatchmakingTicket Ticket(
        int rank,
        int waited,
        int dungeonLevel = 1,
        Guid? player = null
    ) => new(Guid.NewGuid(), player ?? Guid.NewGuid(), rank, dungeonLevel, Now.AddSeconds(-waited));
}
