using System.Security.Cryptography;
using System.Text;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>Party rules shared by the lobby commands (ADR-GLOB-012).</summary>
internal static class LobbyRules
{
    private const int MaxDungeonLevelGap = 2;

    public static GameSessionMember? PresentMemberOf(GameSession session, Guid playerId) =>
        session.Members.SingleOrDefault(member =>
            member.IsPresent && member.Hero.PlayerId == playerId
        );

    public static async Task EnsureNotSearchingAsync(
        IGameSessionRepository repository,
        Guid heroId,
        CancellationToken cancellationToken
    )
    {
        if (await repository.IsHeroSearchingAsync(heroId, cancellationToken))
            throw new ConflictException(
                "This hero is looking for a match: cancel the search first."
            );
    }

    public static void EnsureRoomFor(GameSession session)
    {
        if (session.Members.Count(member => member.IsPresent) >= GameSession.MaxMembers)
            throw new ConflictException("The lobby is full.");
    }

    public static void EnsureCompatibleLevels(IEnumerable<Hero> heroes)
    {
        int[] levels = [.. heroes.Select(hero => hero.DungeonLevel)];
        if (levels.Length > 0 && levels.Max() - levels.Min() > MaxDungeonLevelGap)
            throw new ConflictException("Heroes' dungeon levels must be within two levels.");
    }

    public static void Leave(GameSessionMember member, DateTimeOffset now)
    {
        member.MemberStatus = GameSessionMemberStatus.Left;
        member.LeftAt = now;
        member.IsReady = false;
    }

    /// <summary>
    /// After a departure: an empty lobby closes; otherwise, when the owner left, the member
    /// present the longest takes over.
    /// </summary>
    public static void HandOverOrClose(
        IGameSessionRepository repository,
        GameSession session,
        Guid leavingPlayerId,
        DateTimeOffset now
    )
    {
        List<GameSessionMember> remaining =
        [
            .. session
                .Members.Where(member => member.IsPresent)
                .OrderBy(member => member.JoinedAt)
                .ThenBy(member => member.HeroId),
        ];
        if (remaining.Count == 0)
        {
            GameSessionTermination.Close(
                repository,
                session,
                GameSessionStatus.Abandoned,
                "LobbyEmpty",
                "player",
                now
            );
            return;
        }

        if (session.OwnerPlayerId != leavingPlayerId)
            return;

        session.OwnerPlayerId = remaining[0].Hero.PlayerId;
        GameSessionTransitions.RecordWithoutChange(
            repository,
            session,
            cause: "OwnershipTransferred",
            actor: "player",
            now
        );
    }

    public static string Fingerprint(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static IdempotencyKey Key(
        Guid key,
        Guid playerId,
        string scope,
        string fingerprint,
        Guid sessionId,
        DateTimeOffset now
    ) =>
        new()
        {
            Key = key,
            PlayerId = playerId,
            Scope = scope,
            RequestFingerprint = fingerprint,
            ProducedResourceId = sessionId,
            ExpiresAt = now.AddDays(1),
        };
}
