namespace Player.Infrastructure.Grpc.Configuration;

public sealed class LeaderboardGrpcClientOptions
{
    public const string SectionName = "Grpc:Leaderboard";

    public string Address { get; init; } = "http://localhost:8083";

    // A search waits on this call: short, with a fallback, rather than a long wait.
    public int TimeoutSeconds { get; init; } = 2;
}
