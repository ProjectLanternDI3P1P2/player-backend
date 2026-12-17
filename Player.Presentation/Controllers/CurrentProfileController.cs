using Microsoft.AspNetCore.Mvc;
using Player.Presentation.Authentication;

namespace Player.Presentation.Controllers;

[ApiController]
[Route("api/player/v1/me/profile")]
public sealed class CurrentProfileController(ICurrentPlayerResolver currentPlayer) : ControllerBase
{
    [HttpPost]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> EnsureProfileAsync(CancellationToken cancellationToken)
    {
        string? handle = await currentPlayer.ResolvePublicHandleAsync(
            HttpContext,
            cancellationToken
        );
        return handle is null ? NotFound() : Ok(new { publicHandle = handle });
    }
}
