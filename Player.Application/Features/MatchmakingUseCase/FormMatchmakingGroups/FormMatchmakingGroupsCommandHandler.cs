using MediatR;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.MatchmakingUseCase.FormMatchmakingGroups;

public sealed class FormMatchmakingGroupsCommandHandler(
    IMatchmakingRepository matchmaking,
    IGameSessionRepository sessions,
    MatchmakingRules rules,
    IClock clock
) : IRequestHandler<FormMatchmakingGroupsCommand, IReadOnlyList<FormedMatch>>
{
    public async Task<IReadOnlyList<FormedMatch>> Handle(
        FormMatchmakingGroupsCommand request,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<MatchmakingQueueEntry>? waiting = await matchmaking.TryLockWaitingAsync(
            cancellationToken
        );
        if (waiting is null || waiting.Count == 0)
            return [];

        DateTimeOffset now = clock.UtcNow;
        List<MatchmakingQueueEntry> usable = [];
        foreach (MatchmakingQueueEntry entry in waiting)
        {
            if (await IsStaleAsync(entry, now, cancellationToken) is { } reason)
            {
                entry.Status = reason;
                entry.LeftAt = now;
                matchmaking.AddOutboxMessage(StatisticsMessages.MatchmakingResolved(entry));
            }
            else
            {
                usable.Add(entry);
            }
        }

        Dictionary<Guid, MatchmakingQueueEntry> byId = usable.ToDictionary(entry => entry.Id);
        IReadOnlyList<IReadOnlyList<Guid>> plan = MatchmakingPlanner.Plan(
            [
                .. usable.Select(entry => new MatchmakingTicket(
                    entry.Id,
                    entry.PlayerId,
                    entry.RankAtEntry,
                    entry.Hero.DungeonLevel,
                    entry.EnteredAt
                )),
            ],
            now,
            rules
        );

        List<FormedMatch> formed = [];
        foreach (IReadOnlyList<Guid> entryIds in plan)
            formed.Add(Form([.. entryIds.Select(id => byId[id])], now));
        return formed;
    }

    /// <summary>Why a waiting entry is dropped: it ran too long, or its hero can no longer play.</summary>
    private async Task<string?> IsStaleAsync(
        MatchmakingQueueEntry entry,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (now - entry.EnteredAt >= TimeSpan.FromSeconds(rules.ExpireAfterSeconds))
            return MatchmakingQueueStatus.Expired;
        if (entry.Hero.IsDeleted)
            return MatchmakingQueueStatus.Cancelled;
        return
            await sessions.FindOpenSessionIdForHeroAsync(entry.HeroId, cancellationToken)
                is not null
            ? MatchmakingQueueStatus.Cancelled
            : null;
    }

    private FormedMatch Form(List<MatchmakingQueueEntry> members, DateTimeOffset now)
    {
        // The player who waited the longest comes first, and owns the lobby.
        MatchmakingQueueEntry owner = members[0];
        var group = new MatchmakingGroup
        {
            Id = Guid.NewGuid(),
            Status = "Formed",
            MinNewGamePlusLevel = members.Min(entry => entry.NewGamePlusLevelAtEntry),
            MaxNewGamePlusLevel = members.Max(entry => entry.NewGamePlusLevelAtEntry),
            FormedAt = now,
        };
        matchmaking.AddGroup(group);

        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = owner.PlayerId,
            OwnerPlayerId = owner.PlayerId,
            InviteCode = InviteCode.New(),
            MatchmakingGroupId = group.Id,
            Status = GameSessionStatus.None,
            CreatedAt = now,
            Mode = "Party",
        };
        foreach (MatchmakingQueueEntry entry in members)
        {
            session.Members.Add(
                new GameSessionMember
                {
                    HeroId = entry.HeroId,
                    Hero = entry.Hero,
                    MemberStatus = GameSessionMemberStatus.Active,
                    JoinedAt = now,
                }
            );
            entry.Status = MatchmakingQueueStatus.Matched;
            entry.GroupId = group.Id;
            entry.LeftAt = now;
        }

        sessions.Add(session);
        GameSessionTransition transition = GameSessionTransitions.Apply(
            sessions,
            session,
            GameSessionStatus.Lobby,
            cause: "MatchFormed",
            actor: "matchmaking",
            now
        );
        foreach (MatchmakingQueueEntry entry in members)
        {
            matchmaking.AddOutboxMessage(StatisticsMessages.MatchmakingResolved(entry, transition));
            sessions.AddOutboxMessage(
                LobbyEventMessages.Joined(
                    session,
                    transition,
                    entry.PlayerId,
                    entry.HeroId,
                    isCreator: entry == owner,
                    causationId: group.Id
                )
            );
        }

        return new FormedMatch(session.Id, [.. members.Select(entry => entry.PlayerId)]);
    }
}
