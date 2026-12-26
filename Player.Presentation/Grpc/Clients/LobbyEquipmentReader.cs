using Grpc.Core;
using Player.Application.Features.GameSessionUseCase;
using Reward.Contracts.V1;

namespace Player.Presentation.Grpc.Clients;

/// <summary>Reads cosmetic equipment only for heroes in a lobby the caller can view.</summary>
public sealed class LobbyEquipmentReader(
    RewardInventoryService.RewardInventoryServiceClient? client = null
)
{
    public async Task<SessionHero> ReadAsync(SessionHero hero, CancellationToken cancellationToken)
    {
        if (client is null)
            return hero;

        try
        {
            var reply = await client.GetActiveEquipmentAsync(
                new GetActiveEquipmentRequest { HeroId = hero.Id.ToString("D") },
                deadline: DateTime.UtcNow.AddSeconds(1),
                cancellationToken: cancellationToken
            );
            if (!Guid.TryParse(reply.HeroId, out var owner) || owner != hero.Id)
                return hero;

            return hero with
            {
                Equipment =
                [
                    .. reply
                        .Slots.Where(slot => slot.EquippedItem is not null)
                        .Select(slot => slot.EquippedItem)
                        .DistinctBy(item => item.ItemInstanceId)
                        .Select(item => new SessionEquipmentItem(
                            item.Type,
                            item.Name,
                            item.Rarity
                        )),
                ],
            };
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return exception.StatusCode == StatusCode.NotFound
                ? hero with
                {
                    Equipment = [],
                }
                : hero;
        }
    }
}
