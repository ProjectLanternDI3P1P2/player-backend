using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Player.Contracts.V1;
using Player.Infrastructure.Persistence;

namespace Player.Presentation.Grpc.Services;

public sealed class PlayerIdentityGrpcService(PlayerDbContext dbContext)
    : PlayerIdentityService.PlayerIdentityServiceBase
{
    public override async Task<ResolvePlayerIdReply> ResolvePlayerId(
        ResolvePlayerIdRequest request,
        ServerCallContext context
    )
    {
        string externalUserId = request.ExternalUserId.Trim();
        if (externalUserId.Length == 0)
            throw new RpcException(
                new Status(StatusCode.InvalidArgument, "External user ID is required.")
            );

        Guid? playerId = await dbContext
            .Players.Where(player =>
                player.ExternalUserId == externalUserId && player.AnonymizedAt == null
            )
            .Select(player => (Guid?)player.Id)
            .SingleOrDefaultAsync(context.CancellationToken);

        if (playerId is null)
            throw new RpcException(new Status(StatusCode.NotFound, "Player not found."));

        return new ResolvePlayerIdReply { PlayerId = playerId.Value.ToString() };
    }
}
