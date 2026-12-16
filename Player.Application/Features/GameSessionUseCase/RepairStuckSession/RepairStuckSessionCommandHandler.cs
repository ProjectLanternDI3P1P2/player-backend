using MediatR;
using Microsoft.Extensions.Options;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;
using ILogger = Serilog.ILogger;

namespace Player.Application.Features.GameSessionUseCase.RepairStuckSession;

/// <summary>
/// US-PLAYER-18. Never a silent update: the transition records the operator (Actor) and the
/// reason (Cause), and the repair is logged. Like CloseEndedRun, it publishes no event and
/// does not call Dungeon.
/// </summary>
public sealed class RepairStuckSessionCommandHandler(
    IGameSessionRepository repository,
    IClock clock,
    IOptions<StuckSessionsOptions> options,
    ILogger logger
) : IRequestHandler<RepairStuckSessionCommand, RepairStuckSessionResult>
{
    public async Task<RepairStuckSessionResult> Handle(
        RepairStuckSessionCommand request,
        CancellationToken cancellationToken
    )
    {
        // Row lock: a concurrent close by Dungeon either committed first (the session is no
        // longer stuck and the repair is refused) or waits for this transaction.
        GameSession? session = await repository.GetByIdForUpdateAsync(
            request.SessionId,
            cancellationToken
        );
        if (session is null)
            throw new KeyNotFoundException($"Game session '{request.SessionId}' was not found.");

        DateTimeOffset now = clock.UtcNow;
        StuckSessionsOptions settings = options.Value;
        if (!StuckSessionRules.IsStuck(session, StuckSessionRules.InactiveSince(now, settings)))
            throw new ConflictException(
                $"Game session '{session.Id}' is not stuck: only a Pending or Active session without activity for {settings.InactivityThresholdMinutes} minutes can be repaired."
            );

        GameSessionStatus previousStatus = session.Status;
        string reason = request.Reason!.Trim();
        string actor = RepairStuckSessionCommand.ActorPrefix + request.OperatorUserId;
        GameSessionTermination.Close(
            repository,
            session,
            GameSessionStatus.Failed,
            RepairStuckSessionCommand.CausePrefix + reason,
            actor,
            now
        );

        logger.Warning(
            "Operator {OperatorUserId} repaired stuck game session {SessionId} from {PreviousStatus} to {TargetStatus}: {Reason}",
            request.OperatorUserId,
            session.Id,
            previousStatus,
            GameSessionStatus.Failed,
            reason
        );

        return new RepairStuckSessionResult(
            GameSessionSnapshot.From(session),
            previousStatus.ToString(),
            actor,
            now
        );
    }
}
