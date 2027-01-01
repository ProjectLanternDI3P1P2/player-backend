using Player.Domain.Entities;
using Player.Domain.Exceptions;

namespace Player.Domain.Services;

// Kept separate from starting attributes, including for heroes created before allocation existed.
public sealed record AttributePoints(int Strength, int Endurance, int Agility, int Intelligence)
{
    public static int Budget(Hero hero) => 2 * Math.Max(0, hero.Level - 1);

    public static AttributePoints Spent(Hero hero) =>
        new(
            hero.AllocatedStrength,
            hero.AllocatedEndurance,
            hero.AllocatedAgility,
            hero.AllocatedIntelligence
        );

    public static AttributePoints Total(Hero hero) =>
        new(
            hero.Strength + hero.AllocatedStrength,
            hero.Endurance + hero.AllocatedEndurance,
            hero.Agility + hero.AllocatedAgility,
            hero.Intelligence + hero.AllocatedIntelligence
        );

    // Only natural attributes grow automatically. The 5% slope leaves room for manual points.
    public static AttributePoints Power(Hero hero)
    {
        int Grow(int value) =>
            (int)
                Math.Round(
                    value * (1 + 0.05m * Math.Max(0, hero.Level - 1)),
                    MidpointRounding.AwayFromZero
                );
        return new(
            Grow(hero.Strength) + hero.AllocatedStrength,
            Grow(hero.Endurance) + hero.AllocatedEndurance,
            Grow(hero.Agility) + hero.AllocatedAgility,
            Grow(hero.Intelligence) + hero.AllocatedIntelligence
        );
    }

    public void Assign(Hero hero)
    {
        if (
            Strength < 0
            || Endurance < 0
            || Agility < 0
            || Intelligence < 0
            || (long)Strength + Endurance + Agility + Intelligence > Budget(hero)
        )
            throw new BadRequestException(
                "Attribute points must be non-negative and within the level budget."
            );
        hero.AllocatedStrength = Strength;
        hero.AllocatedEndurance = Endurance;
        hero.AllocatedAgility = Agility;
        hero.AllocatedIntelligence = Intelligence;
    }
}
