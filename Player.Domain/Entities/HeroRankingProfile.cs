namespace Player.Domain.Entities;

public sealed record HeroRankingProfile(
    Guid HeroId,
    string Name,
    string ClassCode,
    string? PlayerName,
    string? PublicHandle
);
