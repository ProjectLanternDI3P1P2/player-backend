using Player.Domain.Entities;

namespace Player.Application.Features.MatchmakingUseCase;

/// <summary>
/// The number two heroes are compared on to be matched (ADR-GLOB-012): a hero's standing in the
/// ranking as a percentile from 0 (first) to 100 (last). Unranked heroes and unavailable
/// rankings also use 100. MatchmakingRank.Known distinguishes an observed percentile.
/// </summary>
public interface IHeroRankProvider
{
    Task<MatchmakingRank> GetRankAsync(Hero hero, CancellationToken cancellationToken);
}

/// <summary>How a position in the ranking becomes the number heroes are matched on.</summary>
public static class HeroRankScale
{
    /// <summary>What a hero nobody ranked gets, and what a ranking that cannot be read gives everyone.</summary>
    public const int Unranked = 100;

    /// <summary>
    /// 0 for the first of the ranking, 100 for the last; a lone ranked hero is 0. A hero with no
    /// position, or an empty ranking, is <see cref="Unranked"/>.
    /// </summary>
    public static int Percentile(long? rank, long rankedHeroes)
    {
        if (rank is not { } position || position < 1 || rankedHeroes < 1)
            return Unranked;
        if (rankedHeroes == 1)
            return 0;

        long clamped = Math.Min(position, rankedHeroes);
        return (int)Math.Round((clamped - 1) * 100.0 / (rankedHeroes - 1));
    }
}

/// <summary>
/// The progression the hero already has: its dungeon level. Kept for a deployment with no
/// Leaderboard to ask, and for tests; Player asks Leaderboard (see the gRPC provider).
/// </summary>
public sealed class DungeonLevelHeroRankProvider : IHeroRankProvider
{
    public Task<MatchmakingRank> GetRankAsync(Hero hero, CancellationToken cancellationToken) =>
        Task.FromResult(new MatchmakingRank(hero.DungeonLevel, false));
}

public readonly record struct MatchmakingRank(int Value, bool Known);
