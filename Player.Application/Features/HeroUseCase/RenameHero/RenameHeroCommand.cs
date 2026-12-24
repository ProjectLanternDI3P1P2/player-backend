using Player.Application.Abstractions;
using Player.Application.Features.GameSessionUseCase;

namespace Player.Application.Features.HeroUseCase.RenameHero;

public sealed record RenameHeroCommand(Guid PlayerId, Guid HeroId, string Name)
    : ICommand<GameSessionSnapshot?>;
