using Player.Domain.Entities;

namespace Player.Domain.Services;

/// <summary>
/// Turns a hero's attributes into the statistics Combat fights with. Kept in one place
/// because the balance is expected to change; the formulas are documented in
/// docs/player/combatant_snapshot.en.md.
/// </summary>
public static class CombatantStatsCalculator
{
    public const int HealthPerEndurance = 6;
    public const int ManaPerIntelligence = 3;

    /// <summary>Share of its level-1 value a stat gains per level above 1 (defense excluded).</summary>
    public const decimal GrowthPerLevel = 0.10m;

    /// <summary>Classes whose attack scales with Intelligence instead of Strength.</summary>
    private static readonly HashSet<string> IntelligenceClasses = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "mage",
        "shaman",
    };

    public static CombatantStats Calculate(Hero hero, HeroClass heroClass)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(heroClass);

        int maxHp = Math.Max(1, heroClass.BaseHealth + (hero.Endurance * HealthPerEndurance));
        int maxMana = Math.Max(0, heroClass.BaseMana + (hero.Intelligence * ManaPerIntelligence));
        int attack = IntelligenceClasses.Contains(hero.ClassCode)
            ? hero.Intelligence
            : hero.Strength;
        // A level below 1 never happens for a real hero; it is treated as level 1.
        decimal growth = 1 + (GrowthPerLevel * Math.Max(0, hero.Level - 1));

        return new CombatantStats(
            Grow(maxHp, growth) + hero.AllocatedEndurance * HealthPerEndurance,
            Grow(maxMana, growth) + hero.AllocatedIntelligence * ManaPerIntelligence,
            Grow(Math.Max(0, attack), growth)
                + (
                    IntelligenceClasses.Contains(hero.ClassCode)
                        ? hero.AllocatedIntelligence
                        : hero.AllocatedStrength
                ),
            Defense: 0, // heroes have no defense attribute; field kept for the Combat contract
            Grow(Math.Max(0, hero.Agility), growth) + hero.AllocatedAgility
        );
    }

    private static int Grow(int levelOneValue, decimal growth) =>
        (int)Math.Round(levelOneValue * growth, MidpointRounding.AwayFromZero);
}

public sealed record CombatantStats(int MaxHp, int MaxMana, int Attack, int Defense, int Speed);
