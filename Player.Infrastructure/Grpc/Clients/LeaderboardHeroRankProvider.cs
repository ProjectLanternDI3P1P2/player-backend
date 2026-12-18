using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Features.MatchmakingUseCase;
using Player.Domain.Entities;
using Player.Infrastructure.Grpc.Configuration;
using Player.Infrastructure.Grpc.Rank.V1;

namespace Player.Infrastructure.Grpc.Clients;

/// <summary>
/// Asks Leaderboard where a hero stands (internal gRPC) and turns the position into the percentile
/// heroes are matched on. When Leaderboard cannot answer, the hero counts as unranked: a search
/// must never fail for that, and the dungeon-level rule of a party still holds.
/// </summary>
public sealed class LeaderboardHeroRankProvider(
    LeaderboardRankService.LeaderboardRankServiceClient client,
    IOptions<LeaderboardGrpcClientOptions> options,
    ILogger<LeaderboardHeroRankProvider> logger
) : IHeroRankProvider
{
    public async Task<int> GetRankAsync(Hero hero, CancellationToken cancellationToken)
    {
        try
        {
            GetHeroRankReply reply = await client.GetHeroRankAsync(
                new GetHeroRankRequest { HeroId = hero.Id.ToString("D") },
                new CallOptions(
                    deadline: DateTime.UtcNow.AddSeconds(options.Value.TimeoutSeconds),
                    cancellationToken: cancellationToken
                )
            );
            return HeroRankScale.Percentile(reply.Ranked ? reply.Rank : null, reply.RankedHeroes);
        }
        catch (RpcException exception)
            when (exception.StatusCode
                    is StatusCode.Unavailable
                        or StatusCode.DeadlineExceeded
                        or StatusCode.Internal
                        or StatusCode.Unknown
                        or StatusCode.Unimplemented
            )
        {
            logger.LogWarning(
                exception,
                "Leaderboard could not rank hero {HeroId}; it counts as unranked.",
                hero.Id
            );
            return HeroRankScale.Unranked;
        }
    }
}
