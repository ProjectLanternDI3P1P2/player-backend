using FluentAssertions;
using Player.Domain.Entities;
using Player.Domain.Services;

namespace Player.Test.Domain.Services;

public sealed class CombatantStatsCalculatorTests
{
    [Fact]
    public void Calculate_Warrior_AttacksWithStrength()
    {
        Hero hero = Hero("warrior", strength: 18, endurance: 16, agility: 9, intelligence: 7);

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, Class(60, 0));

        stats
            .Should()
            .Be(new CombatantStats(MaxHp: 156, MaxMana: 21, Attack: 18, Defense: 0, Speed: 9));
    }

    [Theory]
    [InlineData("mage")]
    [InlineData("shaman")]
    [InlineData("MAGE")]
    public void Calculate_Caster_AttacksWithIntelligence(string classCode)
    {
        Hero hero = Hero(classCode, strength: 6, endurance: 9, agility: 14, intelligence: 20);

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, Class(45, 0));

        stats.Attack.Should().Be(20);
        stats.MaxHp.Should().Be(99);
        stats.MaxMana.Should().Be(60);
        stats.Defense.Should().Be(0);
        stats.Speed.Should().Be(14);
    }

    [Fact]
    public void Calculate_ClassWithBaseMana_AddsIt()
    {
        Hero hero = Hero("mage", strength: 1, endurance: 1, agility: 1, intelligence: 10);

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, Class(45, 15));

        stats.MaxMana.Should().Be(45);
    }

    [Theory]
    [InlineData("warrior", 60, 1, 156, 21, 18, 9)]
    [InlineData("warrior", 60, 10, 296, 40, 34, 17)]
    [InlineData("shaman", 50, 1, 128, 51, 17, 12)]
    [InlineData("shaman", 50, 10, 243, 97, 32, 23)]
    [InlineData("mage", 45, 1, 99, 60, 20, 14)]
    [InlineData("mage", 45, 5, 139, 84, 28, 20)]
    [InlineData("mage", 45, 10, 188, 114, 38, 27)]
    public void Calculate_StartingHero_GrowsTenPercentOfItsLevelOneValuePerLevel(
        string classCode,
        int baseHealth,
        int level,
        int maxHp,
        int maxMana,
        int attack,
        int speed
    )
    {
        HeroStartingAttributes attributes = HeroStartingAttributes.ForClass(classCode)!;
        Hero hero = Hero(
            classCode,
            attributes.Strength,
            attributes.Endurance,
            attributes.Agility,
            attributes.Intelligence,
            level
        );

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, Class(baseHealth, 0));

        stats.Should().Be(new CombatantStats(maxHp, maxMana, attack, Defense: 0, speed));
    }

    [Fact]
    public void Calculate_HalfwayValue_RoundsAwayFromZero()
    {
        // 15 speed x 1.1 = 16.5: banker's rounding would give 16.
        Hero hero = Hero("warrior", strength: 0, endurance: 0, agility: 15, intelligence: 0, 2);

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, Class(10, 0));

        stats.Speed.Should().Be(17);
    }

    [Fact]
    public void Calculate_NegativeAttributes_NeverReturnsNegativeValues()
    {
        Hero hero = Hero("warrior", strength: -5, endurance: -20, agility: -3, intelligence: -4);

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, Class(10, 0));

        stats.MaxHp.Should().Be(1);
        stats.MaxMana.Should().Be(0);
        stats.Attack.Should().Be(0);
        stats.Defense.Should().Be(0);
        stats.Speed.Should().Be(0);
    }

    private static Hero Hero(
        string classCode,
        int strength,
        int endurance,
        int agility,
        int intelligence,
        int level = 1
    ) =>
        new()
        {
            ClassCode = classCode,
            Level = level,
            Strength = strength,
            Endurance = endurance,
            Agility = agility,
            Intelligence = intelligence,
        };

    private static HeroClass Class(int baseHealth, int baseMana) =>
        new() { BaseHealth = baseHealth, BaseMana = baseMana };
}
