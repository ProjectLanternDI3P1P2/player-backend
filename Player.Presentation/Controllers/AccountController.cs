using MediatR;
using Microsoft.AspNetCore.Mvc;
using Player.Application.Features.PlayerUseCase.DeleteAccount;
using Player.Domain.Exceptions;

namespace Player.Presentation.Controllers;

[ApiController]
[Route("api/player/v1/me/account")]
public sealed class AccountController(
    ISender sender,
    IAccountIdentityDeletion identityDeletion,
    ILogger<AccountController> logger
) : ControllerBase
{
    /// <summary>Irreversibly deletes the current player's account after explicit confirmation.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Delete(
        [FromQuery] bool confirm,
        [FromHeader(Name = "X-User-Id")] string? userId,
        CancellationToken cancellationToken
    )
    {
        string? subject = userId?.Trim();
        if (!Guid.TryParseExact(subject, "D", out Guid id) || id == Guid.Empty)
            throw new UnauthorizedException("The authenticated Keycloak identity is missing.");
        if (!confirm)
            throw new BadRequestException("Explicit account deletion confirmation is required.");
        if (!identityDeletion.IsConfigured)
        {
            logger.LogError("Keycloak account deletion is not configured");
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                detail: "Account deletion is currently unavailable."
            );
        }

        await sender.Send(new DeleteAccountCommand(subject!), cancellationToken);
        try
        {
            await identityDeletion.CompleteAsync(subject!, cancellationToken);
        }
        catch (Exception exception)
            when (exception is HttpRequestException or TaskCanceledException
                && !cancellationToken.IsCancellationRequested
            )
        {
            logger.LogWarning(exception, "Account deletion is pending identity removal");
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                detail: "Identity deletion is pending and will be retried."
            );
        }
        return NoContent();
    }
}
