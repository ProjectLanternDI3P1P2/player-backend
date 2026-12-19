using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.ChangeSessionHero;

public sealed record ChangeSessionHeroCommand(
    Guid PlayerId,
    Guid SessionId,
    Guid HeroId,
    Guid IdempotencyKey
) : ICommand<GameSessionSnapshot>;
