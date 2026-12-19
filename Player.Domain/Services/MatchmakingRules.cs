namespace Player.Domain.Services;

/// <summary>
/// How the matchmaker groups waiting players (ADR-GLOB-012). Bound from the <c>Matchmaking</c>
/// configuration section; every value has a working default.
/// </summary>
public sealed class MatchmakingRules
{
    /// <summary>Turns the background matchmaker off, for tests and for an instance that should not run it.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>A group of this size forms at once.</summary>
    public int TargetSize { get; init; } = 4;

    /// <summary>The smallest group worth forming once its oldest player has waited long enough.</summary>
    public int MinSize { get; init; } = 2;

    /// <summary>Seconds the oldest player waits before a group smaller than the target forms.</summary>
    public int PartialGroupAfterSeconds { get; init; } = 30;

    // Ranks are percentiles (0 best, 100 unranked): a gap is a number of percentage points.

    /// <summary>Rank distance accepted between two players of a group the moment a search starts.</summary>
    public int InitialRankGap { get; init; } = 5;

    /// <summary>Seconds of waiting after which the accepted rank distance grows.</summary>
    public int WidenEverySeconds { get; init; } = 10;

    public int WidenBy { get; init; } = 5;

    /// <summary>The rank distance never grows past this.</summary>
    public int MaxRankGap { get; init; } = 30;

    /// <summary>Seconds after which a search that found nobody is dropped.</summary>
    public int ExpireAfterSeconds { get; init; } = 300;

    /// <summary>Seconds between two formation passes.</summary>
    public int TickSeconds { get; init; } = 2;
}
