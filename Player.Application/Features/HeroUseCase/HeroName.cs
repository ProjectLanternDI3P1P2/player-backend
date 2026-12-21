using FluentValidation;
using Player.Domain.Exceptions;

namespace Player.Application.Features.HeroUseCase;

/// <summary>The hero name rules, shared by creation and renaming.</summary>
internal static class HeroName
{
    public const string AlreadyTakenMessage =
        "A hero with this name already exists for this player.";

    private const string InvalidMessage =
        "Hero name must contain 3 to 24 letters and may include spaces, hyphens, or apostrophes.";

    public static void MustBeHeroName<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Hero name is required.")
            .Must(name => IsValid(name.Trim()))
            .WithMessage(InvalidMessage);

    public static string Normalize(string name)
    {
        string normalized = name.Trim();
        return IsValid(normalized) ? normalized : throw new BadRequestException(InvalidMessage);
    }

    private static bool IsValid(string normalized) =>
        normalized.Length is >= 3 and <= 24
        && char.IsLetter(normalized[0])
        && normalized.All(character => char.IsLetter(character) || character is ' ' or '-' or '\'');
}
