namespace Player.Domain.Enums;

public static class GameSessionStatusExtensions
{
    /// <summary>Statuses in which a session still holds its heroes.</summary>
    public static IReadOnlyList<GameSessionStatus> OpenStatuses { get; } =
    [
        GameSessionStatus.Lobby,
        GameSessionStatus.Pending,
        GameSessionStatus.Active,
        GameSessionStatus.Paused,
    ];

    /// <summary>A terminal session no longer holds its heroes and never leaves its state.</summary>
    public static bool IsTerminal(this GameSessionStatus status) =>
        status
            is GameSessionStatus.Completed
                or GameSessionStatus.Defeated
                or GameSessionStatus.Abandoned
                or GameSessionStatus.Failed;

    /// <summary>The dungeon run exists and is not over: playing or suspended.</summary>
    public static bool IsRunning(this GameSessionStatus status) =>
        status is GameSessionStatus.Active or GameSessionStatus.Paused;

    /// <summary>Whether a session may move from this status to <paramref name="target"/>.</summary>
    public static bool CanTransitionTo(this GameSessionStatus source, GameSessionStatus target) =>
        source.AllowedTargets().Contains(target);

    private static IReadOnlyList<GameSessionStatus> AllowedTargets(this GameSessionStatus source) =>
        source switch
        {
            GameSessionStatus.None => [GameSessionStatus.Lobby],
            GameSessionStatus.Lobby =>
            [
                GameSessionStatus.Pending,
                GameSessionStatus.Active,
                GameSessionStatus.Abandoned,
            ],
            GameSessionStatus.Pending =>
            [
                GameSessionStatus.Active,
                GameSessionStatus.Abandoned,
                GameSessionStatus.Failed,
            ],
            GameSessionStatus.Active =>
            [
                GameSessionStatus.Paused,
                GameSessionStatus.Completed,
                GameSessionStatus.Defeated,
                GameSessionStatus.Abandoned,
                GameSessionStatus.Failed,
            ],
            GameSessionStatus.Paused =>
            [
                GameSessionStatus.Active,
                GameSessionStatus.Completed,
                GameSessionStatus.Defeated,
                GameSessionStatus.Abandoned,
                GameSessionStatus.Failed,
            ],
            GameSessionStatus.Completed
            or GameSessionStatus.Defeated
            or GameSessionStatus.Abandoned
            or GameSessionStatus.Failed => [],
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
        };
}
