namespace Player.Domain.Services;

/// <summary>A player waiting for a match, as the planner sees them.</summary>
public sealed record MatchmakingTicket(
    Guid EntryId,
    Guid PlayerId,
    int Rank,
    int DungeonLevel,
    DateTimeOffset EnteredAt
);

/// <summary>
/// Groups the players who wait. The longest waiting one seeds a group, then the closest ranks join
/// it. The accepted rank distance starts narrow and grows with the seed's wait, so a lone player is
/// matched with someone further away rather than never. Pure: no clock, no storage.
/// </summary>
public static class MatchmakingPlanner
{
    /// <summary>The existing party rule: heroes of a run are at most this many dungeon levels apart.</summary>
    public const int MaxDungeonLevelGap = 2;

    /// <returns>The entry ids of each group to form; the first id is the group's owner.</returns>
    public static IReadOnlyList<IReadOnlyList<Guid>> Plan(
        IReadOnlyCollection<MatchmakingTicket> waiting,
        DateTimeOffset now,
        MatchmakingRules rules
    )
    {
        List<MatchmakingTicket> queue =
        [
            .. waiting.OrderBy(ticket => ticket.EnteredAt).ThenBy(ticket => ticket.EntryId),
        ];
        HashSet<Guid> taken = [];
        List<IReadOnlyList<Guid>> groups = [];

        foreach (MatchmakingTicket seed in queue)
        {
            if (taken.Contains(seed.EntryId))
                continue;

            TimeSpan waited = now - seed.EnteredAt;
            int gap = AcceptedGap(waited, rules);
            List<MatchmakingTicket> group = GroupAround(seed, queue, taken, gap, rules.TargetSize);

            bool full = group.Count >= rules.TargetSize;
            bool patientEnough =
                group.Count >= rules.MinSize
                && waited >= TimeSpan.FromSeconds(rules.PartialGroupAfterSeconds);
            if (!full && !patientEnough)
                continue;

            foreach (MatchmakingTicket member in group)
                taken.Add(member.EntryId);
            groups.Add([.. group.Select(member => member.EntryId)]);
        }

        return groups;
    }

    /// <summary>The seed and the closest ranks compatible with everyone already in the group.</summary>
    private static List<MatchmakingTicket> GroupAround(
        MatchmakingTicket seed,
        List<MatchmakingTicket> queue,
        HashSet<Guid> taken,
        int gap,
        int targetSize
    )
    {
        List<MatchmakingTicket> group = [seed];
        IEnumerable<MatchmakingTicket> candidates = queue
            .Where(ticket => ticket != seed && !taken.Contains(ticket.EntryId))
            .Where(ticket => ticket.PlayerId != seed.PlayerId)
            .OrderBy(ticket => Math.Abs(ticket.Rank - seed.Rank))
            .ThenBy(ticket => ticket.EnteredAt);
        foreach (MatchmakingTicket candidate in candidates)
        {
            if (group.Count >= targetSize)
                break;
            if (group.All(member => Compatible(member, candidate, gap)))
                group.Add(candidate);
        }

        return group;
    }

    public static int AcceptedGap(TimeSpan waited, MatchmakingRules rules)
    {
        int steps = (int)(waited.TotalSeconds / Math.Max(1, rules.WidenEverySeconds));
        return Math.Min(
            rules.MaxRankGap,
            rules.InitialRankGap + (Math.Max(0, steps) * rules.WidenBy)
        );
    }

    private static bool Compatible(MatchmakingTicket a, MatchmakingTicket b, int gap) =>
        Math.Abs(a.Rank - b.Rank) <= gap
        && Math.Abs(a.DungeonLevel - b.DungeonLevel) <= MaxDungeonLevelGap;
}
