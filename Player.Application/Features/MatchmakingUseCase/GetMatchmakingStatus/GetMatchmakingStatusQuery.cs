using MediatR;
using Player.Domain.Repositories;

namespace Player.Application.Features.MatchmakingUseCase.GetMatchmakingStatus;

public sealed record GetMatchmakingStatusQuery(Guid PlayerId) : IRequest<MatchmakingStatus>;

public sealed class GetMatchmakingStatusQueryHandler(IMatchmakingRepository matchmaking)
    : IRequestHandler<GetMatchmakingStatusQuery, MatchmakingStatus>
{
    public async Task<MatchmakingStatus> Handle(
        GetMatchmakingStatusQuery request,
        CancellationToken cancellationToken
    ) =>
        MatchmakingStatus.From(
            await matchmaking.GetWaitingForPlayerAsync(request.PlayerId, cancellationToken)
        );
}
