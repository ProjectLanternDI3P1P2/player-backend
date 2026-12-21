using MediatR;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Application.Features.HeroUseCase.RenameHero;

public sealed class RenameHeroCommandHandler(IHeroRepository repository)
    : IRequestHandler<RenameHeroCommand>
{
    public async Task Handle(RenameHeroCommand request, CancellationToken cancellationToken)
    {
        string name = HeroName.Normalize(request.Name);

        // Creation takes the same lock, so two requests cannot claim one name.
        PlayerEntity? player = await repository.GetPlayerForUpdateAsync(
            request.PlayerId,
            cancellationToken
        );
        if (player is null)
            throw new KeyNotFoundException($"Player '{request.PlayerId}' was not found.");

        // Not GetActiveByIdAndPlayerIdAsync: it is untracked, the new name would not be saved.
        Hero? hero = await repository.GetByIdAndPlayerIdForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        );
        if (hero is null or { IsDeleted: true })
            throw new KeyNotFoundException($"Hero '{request.HeroId}' was not found.");

        if (
            await repository.HeroNameExistsAsync(
                request.PlayerId,
                name,
                exceptHeroId: hero.Id,
                cancellationToken
            )
        )
            throw new BadRequestException(HeroName.AlreadyTakenMessage);

        hero.Name = name;
    }
}
