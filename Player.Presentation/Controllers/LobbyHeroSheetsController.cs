using MediatR;
using Microsoft.AspNetCore.Mvc;
using Player.Application.Features.GameSessionUseCase.GetLobbyHeroSheet;
using Player.Application.Features.HeroUseCase.GetHeroSheet;
using Player.Presentation.Authentication;
using Player.Presentation.Grpc.Clients;

namespace Player.Presentation.Controllers;

[ApiController]
[Route("api/player/v1/lobbies/{sessionId:guid}/heroes")]
public sealed class LobbyHeroSheetsController(
    ISender sender,
    ICurrentPlayerResolver currentPlayer,
    LobbyEquipmentReader equipment
) : ControllerBase
{
    [HttpGet("{heroId:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetSheetAsync(
        Guid sessionId,
        Guid heroId,
        CancellationToken cancellationToken
    )
    {
        var playerId = await currentPlayer.ResolveAsync(HttpContext, cancellationToken);
        var hero = await sender.Send(
            new GetLobbyHeroSheetQuery(playerId, sessionId, heroId),
            cancellationToken
        );
        if (hero is null)
            return NotFound();

        var equipped = await equipment.ReadSheetAsync(hero.Id, cancellationToken);
        return Ok(
            new LobbyHeroSheetResponse(hero, equipped?.Items, equipped?.ActiveWeaponBaseDamage)
        );
    }
}

public sealed record LobbyHeroSheetResponse(
    HeroSheet Hero,
    IReadOnlyList<LobbySheetItem>? Equipment,
    int? ActiveWeaponBaseDamage
);
