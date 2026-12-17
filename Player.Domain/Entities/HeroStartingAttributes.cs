namespace Player.Domain.Entities;

public sealed record HeroStartingAttributes(
    int Strength,
    int Endurance,
    int Agility,
    int Intelligence
)
{
    public static HeroStartingAttributes? ForClass(string classCode) =>
        classCode switch
        {
            "warrior" => new(18, 16, 9, 7),
            "shaman" => new(8, 13, 12, 17),
            "mage" => new(6, 9, 14, 20),
            _ => null,
        };
}
