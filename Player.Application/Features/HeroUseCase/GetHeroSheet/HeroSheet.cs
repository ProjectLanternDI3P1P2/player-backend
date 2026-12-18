namespace Player.Application.Features.HeroUseCase.GetHeroSheet;

public sealed record HeroSheet(
    Guid Id,
    string Name,
    string ClassCode,
    int Level,
    DateTimeOffset CreatedAt,
    HeroAttributes Attributes,
    int MaximumHealth,
    int MaximumMana,
    int Attack,
    int Speed,
    IReadOnlyList<HeroAbility> Abilities,
    HeroAppearance Appearance,
    int DungeonLevel = 1
);

public sealed record HeroAttributes(int Strength, int Endurance, int Agility, int Intelligence);

public sealed record HeroAbility(string Code, string Label, string TargetingType);
