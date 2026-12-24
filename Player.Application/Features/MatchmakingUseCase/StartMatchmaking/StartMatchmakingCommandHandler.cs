using MediatR;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.MatchmakingUseCase.StartMatchmaking;

/// <summary>
/// Puts a hero in the queue. Naturally idempotent: searching again with the same hero changes
/// nothing, so it needs no command id.
/// </summary>
public sealed class StartMatchmakingCommandHandler(
    IMatchmakingRepository matchmaking,
    IGameSessionRepository sessions,
    IHeroRankProvider ranks,
    IClock clock
) : IRequestHandler<StartMatchmakingCommand, MatchmakingStatus>
{
    public async Task<MatchmakingStatus> Handle(
        StartMatchmakingCommand request,
        CancellationToken cancellationToken
    )
    {
        MatchmakingQueueEntry? waiting = await matchmaking.GetWaitingForPlayerAsync(
            request.PlayerId,
            cancellationToken
        );
        if (waiting is not null)
        {
            if (waiting.HeroId != request.HeroId)
                throw new ConflictException(
                    "You are already searching with another hero: cancel that search first."
                );
            return MatchmakingStatus.From(waiting);
        }

        Hero hero = await sessions.GetActiveHeroForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        ) ?? throw new KeyNotFoundException($"Hero '{request.HeroId}' was not found.");
        Guid? openSessionId = await sessions.FindOpenSessionIdForHeroAsync(
            hero.Id,
            cancellationToken
        );
        if (openSessionId is not null)
            throw new HeroAlreadyInSessionException(hero.Id, openSessionId.Value);

        var rank = await ranks.GetRankAsync(hero, cancellationToken);
        var entry = new MatchmakingQueueEntry
        {
            Id = Guid.NewGuid(),
            PlayerId = request.PlayerId,
            HeroId = hero.Id,
            Status = MatchmakingQueueStatus.Waiting,
            NewGamePlusLevelAtEntry = await matchmaking.GetNewGamePlusLevelAsync(
                request.PlayerId,
                cancellationToken
            ),
            RankAtEntry = rank.Value,
            RankKnown = rank.Known,
            EnteredAt = clock.UtcNow,
        };
        matchmaking.Add(entry);
        return MatchmakingStatus.From(entry);
    }
}
