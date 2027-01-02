using Grpc.Core;
using Player.Application.Features.GameSessionUseCase;
using Reward.Contracts.V1;

namespace Player.Presentation.Grpc.Clients;

/// <summary>Reads worn equipment for heroes in a lobby the caller can view.</summary>
public sealed class LobbyEquipmentReader(
    RewardInventoryService.RewardInventoryServiceClient? client = null
)
{
    public async Task<SessionHero> ReadAsync(SessionHero hero, CancellationToken cancellationToken)
    {
        var equipment = await ReadActiveAsync(hero.Id, cancellationToken);
        if (equipment is null)
            return hero;

        return hero with
        {
            Equipment = equipment
                .Slots.Where(slot => slot.EquippedItem is not null)
                .Select(slot => slot.EquippedItem)
                .DistinctBy(item => item.ItemInstanceId)
                .Select(item => new SessionEquipmentItem(item.Type, item.Name, item.Rarity)
                {
                    VisualKey = item.VisualKey,
                })
                .ToArray(),
        };
    }

    public async Task<LobbySheetEquipment?> ReadSheetAsync(
        Guid heroId,
        CancellationToken cancellationToken
    )
    {
        var equipment = await ReadActiveAsync(heroId, cancellationToken);
        if (equipment is null)
            return null;

        var items = equipment
            .Slots.Where(slot => slot.EquippedItem is not null)
            .GroupBy(slot => slot.EquippedItem.ItemInstanceId)
            .Select(slots =>
            {
                var item = slots.First().EquippedItem;
                return new LobbySheetItem(
                    item.ItemInstanceId,
                    item.Type,
                    item.Name,
                    item.Rarity,
                    slots.Select(slot => new LobbySheetSlot(slot.SlotId, slot.SlotName)).ToArray(),
                    item.Modifiers.Select(modifier => new LobbySheetModifier(
                            modifier.Stat,
                            modifier.Value,
                            modifier.Type
                        ))
                        .ToArray()
                )
                {
                    VisualKey = item.VisualKey,
                    Scaling = item.Scaling,
                    Power = item.Power,
                };
            })
            .ToArray();
        return new LobbySheetEquipment(
            items,
            equipment.HasActiveWeaponBaseDamage ? equipment.ActiveWeaponBaseDamage : null
        );
    }

    private async Task<ActiveEquipmentReply?> ReadActiveAsync(
        Guid heroId,
        CancellationToken cancellationToken
    )
    {
        if (client is null)
            return null;

        try
        {
            var reply = await client.GetActiveEquipmentAsync(
                new GetActiveEquipmentRequest { HeroId = heroId.ToString("D") },
                deadline: DateTime.UtcNow.AddSeconds(1),
                cancellationToken: cancellationToken
            );
            return Guid.TryParse(reply.HeroId, out var owner) && owner == heroId ? reply : null;
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return exception.StatusCode == StatusCode.NotFound
                ? new ActiveEquipmentReply
                {
                    HeroId = heroId.ToString("D"),
                    ActiveWeaponBaseDamage = 0,
                }
                : null;
        }
    }
}

public sealed record LobbySheetEquipment(
    IReadOnlyList<LobbySheetItem> Items,
    int? ActiveWeaponBaseDamage
);

public sealed record LobbySheetItem(
    string Id,
    string Type,
    string Name,
    string Rarity,
    IReadOnlyList<LobbySheetSlot> EquippedSlots,
    IReadOnlyList<LobbySheetModifier> Stats
)
{
    public Reward.Contracts.V1.EquipmentPower? Power { get; init; }
    public Reward.Contracts.V1.WeaponScaling? Scaling { get; init; }
    public string VisualKey { get; init; } = string.Empty;
}

public sealed record LobbySheetSlot(string Id, string Name);

public sealed record LobbySheetModifier(string Stat, double Value, string Type);
