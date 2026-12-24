using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>
/// Single place that changes the status of a session. Every change is checked against the
/// allowed transitions and recorded as a <see cref="GameSessionTransition"/>, so that the
/// history of a session can always be traced.
/// </summary>
public static class GameSessionTransitions
{
    /// <summary>
    /// Moves the session to a non-terminal status. A terminal status also stamps the end of the
    /// session and releases its heroes, so it only goes through <see cref="GameSessionTermination.Close"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The target is a terminal status.</exception>
    /// <exception cref="InvalidSessionTransitionException">The current status does not allow it.</exception>
    public static GameSessionTransition Apply(
        IGameSessionRepository repository,
        GameSession session,
        GameSessionStatus target,
        string cause,
        string actor,
        DateTimeOffset now
    )
    {
        if (target.IsTerminal())
            throw new ArgumentException(
                $"'{target}' ends the session: use {nameof(GameSessionTermination)}.{nameof(GameSessionTermination.Close)}.",
                nameof(target)
            );

        return Move(repository, session, target, cause, actor, now);
    }

    internal static GameSessionTransition Move(
        IGameSessionRepository repository,
        GameSession session,
        GameSessionStatus target,
        string cause,
        string actor,
        DateTimeOffset now
    )
    {
        if (!session.Status.CanTransitionTo(target))
            throw new InvalidSessionTransitionException(session.Id, session.Status, target);

        return Record(repository, session, target, cause, actor, now);
    }

    /// <summary>
    /// Records a fact that keeps the status, such as a hero change inside the lobby: the audit
    /// shows the current status as both source and target.
    /// </summary>
    internal static GameSessionTransition RecordWithoutChange(
        IGameSessionRepository repository,
        GameSession session,
        string cause,
        string actor,
        DateTimeOffset now
    ) => Record(repository, session, session.Status, cause, actor, now);

    private static GameSessionTransition Record(
        IGameSessionRepository repository,
        GameSession session,
        GameSessionStatus target,
        string cause,
        string actor,
        DateTimeOffset now
    )
    {
        var transition = new GameSessionTransition
        {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            SourceStatus = session.Status,
            TargetStatus = target,
            Cause = cause,
            Actor = actor,
            OccurredAt = now,
        };
        session.TransitionSequence = checked(session.TransitionSequence + 1);
        repository.AddTransition(transition);
        session.Status = target;
        // A recovered Dungeon departure may be older than a more recent local transition.
        if (session.LastActiveAt is null || session.LastActiveAt < now)
            session.LastActiveAt = now;
        return transition;
    }
}
