using MediatR;
using Microsoft.AspNetCore.Mvc;
using Player.Application.Abstractions;
using Player.Application.Features.GameSessionUseCase.ListStuckSessions;
using Player.Application.Features.GameSessionUseCase.RepairStuckSession;
using Player.Presentation.Authentication;
using Player.Presentation.DTO;

namespace Player.Presentation.Controllers;

/// <summary>
/// US-PLAYER-18. Operator view and repair of stuck game sessions. Restricted to the
/// player-ops role; does not use ICurrentPlayerResolver, which creates players.
/// </summary>
[ApiController]
[Route("api/player/v1/ops")]
[OpsRoleRequired]
public sealed class OpsSessionsController(ISender sender, IStuckSessionMetrics metrics)
    : ControllerBase
{
    private const string NoStoreCacheControl = "no-store";

    [HttpGet("stuck-sessions")]
    public async Task<IActionResult> ListStuckSessionsAsync(CancellationToken cancellationToken)
    {
        StuckSessionReport report = await sender.Send<StuckSessionReport>(
            new ListStuckSessionsQuery(),
            cancellationToken
        );
        Response.Headers.CacheControl = NoStoreCacheControl;
        return Ok(report);
    }

    [HttpPost("sessions/{sessionId:guid}/repair")]
    public async Task<IActionResult> RepairAsync(
        Guid sessionId,
        RepairStuckSessionRequest request,
        CancellationToken cancellationToken
    )
    {
        string operatorUserId = OperatorIdentity.GetResolved(HttpContext);
        RepairStuckSessionResult result = await sender.Send<RepairStuckSessionResult>(
            new RepairStuckSessionCommand(sessionId, operatorUserId, request.Reason),
            cancellationToken
        );
        // Send returns once the command transaction committed: count only real repairs.
        metrics.RecordRepair();
        Response.Headers.CacheControl = NoStoreCacheControl;
        return Ok(result);
    }
}
