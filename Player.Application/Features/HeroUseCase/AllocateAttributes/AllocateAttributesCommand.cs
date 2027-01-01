using MediatR;
using Player.Application.Abstractions;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.HeroUseCase.AllocateAttributes;

public sealed record AllocateAttributesCommand(
    Guid PlayerId,
    Guid HeroId,
    AttributePoints Allocation
) : ICommand;

public sealed class AllocateAttributesCommandHandler(
    IHeroRepository heroes,
    IGameSessionRepository sessions
) : IRequestHandler<AllocateAttributesCommand>
{
    public async Task Handle(AllocateAttributesCommand request, CancellationToken cancellationToken)
    {
        var hero = await heroes.GetByIdAndPlayerIdForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        );
        if (hero is null or { IsDeleted: true })
            throw new KeyNotFoundException("Hero not found.");
        var open = await sessions.ListOpenSessionsForHeroForUpdateAsync(hero.Id, cancellationToken);
        if (open.Any(s => s.Status.IsRunning() || s.Status == GameSessionStatus.Pending))
            throw new ConflictException("Attributes can only be changed outside a run.");
        request.Allocation.Assign(hero);
    }
}
