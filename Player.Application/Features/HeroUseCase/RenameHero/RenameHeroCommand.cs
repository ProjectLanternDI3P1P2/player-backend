using Player.Application.Abstractions;

namespace Player.Application.Features.HeroUseCase.RenameHero;

public sealed record RenameHeroCommand(Guid PlayerId, Guid HeroId, string Name) : ICommand;
