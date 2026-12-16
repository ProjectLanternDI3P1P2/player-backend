using Player.Domain.Enums;

namespace Player.Domain.Exceptions;

/// <summary>A game session was asked to move to a state its current state does not allow.</summary>
public sealed class InvalidSessionTransitionException(
    Guid sessionId,
    GameSessionStatus source,
    GameSessionStatus target
) : ConflictException($"Session '{sessionId}' cannot move from '{source}' to '{target}'.")
{
    public Guid SessionId { get; } = sessionId;
    public GameSessionStatus SourceStatus { get; } = source;
    public GameSessionStatus TargetStatus { get; } = target;
}
