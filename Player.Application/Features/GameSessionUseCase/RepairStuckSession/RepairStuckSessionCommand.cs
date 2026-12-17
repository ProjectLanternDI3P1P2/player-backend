using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.RepairStuckSession;

/// <summary>US-PLAYER-18. An operator closes a stuck session as Failed and releases its heroes.</summary>
public sealed record RepairStuckSessionCommand(
    Guid SessionId,
    string OperatorUserId,
    string? Reason
) : ICommand<RepairStuckSessionResult>
{
    public const string CausePrefix = "OperatorRepair: ";
    public const string ActorPrefix = "operator:";

    // game_session.termination_reason and game_session_transition.cause are varchar(100):
    // 100 - "OperatorRepair: ".Length (16).
    public const int MaxReasonLength = 84;

    // game_session_transition.actor is varchar(100): 100 - "operator:".Length (9).
    public const int MaxOperatorUserIdLength = 91;
}
