using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.CloseEndedRun;

/// <summary>
/// Closes the session whose run is over and releases its heroes. Dungeon delivers the end at
/// least once: an unknown session, another run or a session already closed changes nothing.
/// </summary>
public sealed class CloseEndedRunCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<CloseEndedRunCommand>
{
    public async Task Handle(CloseEndedRunCommand request, CancellationToken cancellationToken)
    {
        GameSession? session = await repository.GetByIdForUpdateAsync(
            request.GameSessionId,
            cancellationToken
        );
        if (
            session is null
            || session.DungeonRunId != request.DungeonRunId
            || session.EndedAt is not null
        )
            return;

        if (request.Outcome == RunOutcome.Abandoned)
        {
            GameSessionTermination.AbandonRun(
                repository,
                session,
                "dungeon",
                clock.UtcNow,
                request.OccurredAt
            );
            return;
        }

        (GameSessionStatus status, string cause) = request.Outcome switch
        {
            RunOutcome.Won => (GameSessionStatus.Completed, "Victory"),
            RunOutcome.Lost => (GameSessionStatus.Defeated, "Defeat"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(request),
                request.Outcome,
                "A run ends won, lost or abandoned."
            ),
        };

        RecordProgression(session, request);
        GameSessionTermination.Close(
            repository,
            session,
            status,
            cause,
            actor: "dungeon",
            clock.UtcNow
        );
    }

    private void RecordProgression(GameSession session, CloseEndedRunCommand request)
    {
        // Old sessions have no reliable snapshot of the dungeon level or starting roster.
        if (session.ProgressionRecorded || session.DungeonLevel is null)
            return;

        bool won = request.Outcome == RunOutcome.Won && request.FinalFloorNumber == 4;
        foreach (
            GameSessionMember member in session.Members.Where(m =>
                m.DungeonRunId == request.DungeonRunId
            )
        )
        {
            // Dungeon reports the survivors. A departure after the boss died, but
            // before this delivery, must not take their victory away.
            bool present = member.IsPresent || member.LeftAt >= request.OccurredAt;
            bool eligible =
                won
                && present
                && request.Participants.Contains(
                    new DungeonParticipant(member.HeroId, member.Hero.PlayerId)
                );
            int? before = eligible ? member.Hero.DungeonLevel : member.DungeonLevelAtStart;
            if (eligible)
                member.Hero.DungeonLevel = checked(member.Hero.DungeonLevel + 1);

            // A departed hero may already have progressed in a different session.
            member.DungeonLevelAfter = eligible
                ? member.Hero.DungeonLevel
                : member.DungeonLevelAtStart;
            if (before is { } level)
            {
                string reason =
                    eligible ? "victory"
                    : !present ? "left"
                    : request.Outcome == RunOutcome.Lost ? "defeat"
                    : "not_winner";
                repository.AddOutboxMessage(
                    StatisticsMessages.Progress(
                        session.Id,
                        member,
                        level,
                        eligible,
                        reason,
                        request.OccurredAt
                    )
                );
            }
        }
        session.ProgressionRecorded = true;
    }
}
