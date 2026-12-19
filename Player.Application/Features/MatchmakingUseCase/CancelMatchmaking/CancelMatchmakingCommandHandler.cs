using MediatR;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.MatchmakingUseCase.CancelMatchmaking;

/// <summary>Leaves the queue. Naturally idempotent: with no search running it changes nothing.</summary>
public sealed class CancelMatchmakingCommandHandler(
    IMatchmakingRepository matchmaking,
    IClock clock
) : IRequestHandler<CancelMatchmakingCommand, MatchmakingStatus>
{
    public async Task<MatchmakingStatus> Handle(
        CancelMatchmakingCommand request,
        CancellationToken cancellationToken
    )
    {
        MatchmakingQueueEntry? waiting = await matchmaking.GetWaitingForPlayerAsync(
            request.PlayerId,
            cancellationToken
        );
        if (waiting is not null)
        {
            waiting.Status = MatchmakingQueueStatus.Cancelled;
            waiting.LeftAt = clock.UtcNow;
        }

        return MatchmakingStatus.Idle;
    }
}
