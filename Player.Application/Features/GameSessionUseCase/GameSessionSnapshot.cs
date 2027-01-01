using Player.Application.Features.HeroUseCase;
using Player.Domain.Entities;
using Player.Domain.Enums;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>
/// What a participant reads of a session: its state, heroes, dungeon reference and timestamps.
/// <see cref="FailureReason"/> holds the termination reason of any terminal state (victory,
/// defeat, abandonment or failure) and stays null while the session is open.
/// </summary>
public sealed record GameSessionSnapshot(
    Guid SessionId,
    Guid CreatorPlayerId,
    string State,
    string Mode,
    IReadOnlyList<SessionHero> Members,
    Guid? DungeonRunId,
    string? DungeonSeed,
    string? FailureReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? LastActiveAt,
    DateTimeOffset? EndedAt,
    bool AlreadyExists,
    int? DungeonLevel = null,
    Guid OwnerPlayerId = default,
    string? InviteCode = null,
    int MaxMembers = GameSession.MaxMembers
)
{
    public static GameSessionSnapshot From(GameSession session, bool alreadyExists = false)
    {
        // An open session lists who is there; a closed one keeps everyone it ever held.
        var members = session.Members.Where(member =>
            member.IsPresent || session.Status.IsTerminal()
        );
        if (session.Status == GameSessionStatus.Lobby)
        {
            members = members
                .OrderByDescending(member => member.Hero.PlayerId == session.OwnerPlayerId)
                .ThenBy(member => member.JoinedAt)
                .ThenBy(member => member.HeroId);
        }

        return new(
            session.Id,
            session.CreatorPlayerId,
            session.Status.ToString(),
            session.Mode,
            members.Select(member => SessionHero.From(member, session.OwnerPlayerId)).ToArray(),
            session.DungeonRunId,
            session.DungeonSeed,
            session.TerminationReason,
            session.CreatedAt,
            session.StartedAt,
            session.LastActiveAt,
            session.EndedAt,
            alreadyExists,
            session.DungeonLevel,
            session.OwnerPlayerId,
            session.InviteCode
        );
    }
}

public sealed record SessionHero(
    Guid Id,
    string Name,
    string ClassCode,
    int Level,
    int DungeonLevel = 1,
    Guid PlayerId = default,
    bool IsOwner = false,
    bool IsReady = false
)
{
    public HeroAppearance? Appearance { get; init; }
    public IReadOnlyList<SessionEquipmentItem>? Equipment { get; init; }

    public static SessionHero From(GameSessionMember member, Guid ownerPlayerId) =>
        new(
            member.Hero.Id,
            member.Hero.Name,
            member.Hero.ClassCode,
            member.Hero.Level,
            member.Hero.DungeonLevel,
            member.Hero.PlayerId,
            member.Hero.PlayerId == ownerPlayerId,
            member.IsReady
        )
        {
            Appearance = HeroAppearance.From(member.Hero),
        };
}

public sealed record SessionEquipmentItem(string Type, string Name, string Rarity)
{
    public string VisualKey { get; init; } = string.Empty;
}
