using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>
/// Single place that moves a session to a terminal state (victory, defeat, abandonment,
/// failure, repair) and releases its heroes so that they can join a new session.
/// Meant to be shared by hero deletion (US-PLAYER-10) and abandon/close (US-PLAYER-16/17).
/// </summary>
public static class GameSessionTermination
{
    public static void AbandonRun(
        IGameSessionRepository repository,
        GameSession session,
        string actor,
        DateTimeOffset now,
        DateTimeOffset? effectiveAt = null
    )
    {
        if (!session.ProgressionRecorded && session.DungeonLevel is not null)
        {
            foreach (
                GameSessionMember member in session.Members.Where(member =>
                    member.DungeonRunId == session.DungeonRunId
                )
            )
            {
                member.DungeonLevelAfter = member.DungeonLevelAtStart;
                if (member.DungeonRunId.HasValue && member.DungeonLevelAtStart is { } level)
                    repository.AddOutboxMessage(
                        StatisticsMessages.Progress(
                            session.Id,
                            member,
                            level,
                            false,
                            "abandoned",
                            effectiveAt ?? now
                        )
                    );
            }
            session.ProgressionRecorded = true;
        }

        Close(repository, session, GameSessionStatus.Abandoned, "PlayerAbandoned", actor, now);
    }

    public static void Close(
        IGameSessionRepository repository,
        GameSession session,
        GameSessionStatus terminalStatus,
        string cause,
        string actor,
        DateTimeOffset now
    )
    {
        if (!terminalStatus.IsTerminal())
            throw new ArgumentException(
                $"'{terminalStatus}' is not a terminal session status.",
                nameof(terminalStatus)
            );
        if (session.EndedAt is not null)
            return;

        GameSessionTransition transition = GameSessionTransitions.Move(
            repository,
            session,
            terminalStatus,
            cause,
            actor,
            now
        );
        if (transition.SourceStatus is GameSessionStatus.Lobby or GameSessionStatus.Pending)
            repository.AddOutboxMessage(StatisticsMessages.LobbyClosed(session, transition));
        session.TerminationReason = cause;
        session.EndedAt = now;

        IEnumerable<GameSessionMember> presentMembers = session.Members.Where(candidate =>
            candidate.LeftAt is null
        );
        foreach (GameSessionMember member in presentMembers)
        {
            member.MemberStatus = GameSessionMemberStatus.Left;
            member.LeftAt = now;
        }
    }
}
