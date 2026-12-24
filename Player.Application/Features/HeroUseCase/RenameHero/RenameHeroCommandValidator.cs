using FluentValidation;

namespace Player.Application.Features.HeroUseCase.RenameHero;

public sealed class RenameHeroCommandValidator : AbstractValidator<RenameHeroCommand>
{
    public RenameHeroCommandValidator() => RuleFor(x => x.Name).MustBeHeroName();
}
