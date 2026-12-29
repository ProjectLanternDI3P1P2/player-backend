using MediatR;
using Player.Application.Features.HeroUseCase.GetHeroSheet;
using Player.Domain.Enums;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase.GetLobbyHeroSheet;

public sealed record GetLobbyHeroSheetQuery(Guid PlayerId, Guid SessionId, Guid HeroId)
    : IRequest<HeroSheet?>;

public sealed class GetLobbyHeroSheetQueryHandler(IGameSessionRepository sessions, ISender sender)
    : IRequestHandler<GetLobbyHeroSheetQuery, HeroSheet?>
{
    public async Task<HeroSheet?> Handle(
        GetLobbyHeroSheetQuery request,
        CancellationToken cancellationToken
    )
    {
        var lobby = await sessions.GetByIdAsync(request.SessionId, cancellationToken);
        if (
            lobby?.Status != GameSessionStatus.Lobby
            || !lobby.Members.Any(member =>
                member.IsPresent && member.Hero.PlayerId == request.PlayerId
            )
        )
            return null;

        var target = lobby.Members.SingleOrDefault(member =>
            member.IsPresent && member.HeroId == request.HeroId
        );
        return target is null
            ? null
            : await sender.Send(
                new GetHeroSheetQuery(target.Hero.PlayerId, target.HeroId),
                cancellationToken
            );
    }
}
