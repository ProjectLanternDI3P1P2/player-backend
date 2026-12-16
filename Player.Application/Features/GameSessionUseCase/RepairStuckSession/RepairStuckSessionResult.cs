namespace Player.Application.Features.GameSessionUseCase.RepairStuckSession;

public sealed record RepairStuckSessionResult(
    GameSessionSnapshot Session,
    string PreviousStatus,
    string RepairedBy,
    DateTimeOffset RepairedAt
);
