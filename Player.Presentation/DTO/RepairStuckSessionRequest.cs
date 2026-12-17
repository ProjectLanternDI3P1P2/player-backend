namespace Player.Presentation.DTO;

/// <summary>Nullable on purpose: a missing reason is a 422 from FluentValidation, not a 400.</summary>
public sealed record RepairStuckSessionRequest(string? Reason);
