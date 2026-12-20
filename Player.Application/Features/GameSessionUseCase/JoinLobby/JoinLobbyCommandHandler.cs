using MediatR;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.JoinLobby;

public sealed class JoinLobbyCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<JoinLobbyCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.join-lobby";

    // One answer for a wrong, closed or started lobby: a code probe learns nothing.
    private const string NotFound = "No open lobby has this code.";

    public async Task<GameSessionSnapshot> Handle(
        JoinLobbyCommand request,
        CancellationToken cancellationToken
    )
    {
        string code = InviteCode.Normalize(request.InviteCode)
            ?? throw new KeyNotFoundException(NotFound);
        string fingerprint = LobbyRules.Fingerprint($"{code}:{request.HeroId:N}");
        if (await ReplayAsync(request, fingerprint, cancellationToken) is { } replay)
            return replay;

        GameSession session = await repository.GetByInviteCodeForUpdateAsync(
            code,
            cancellationToken
        ) ?? throw new KeyNotFoundException(NotFound);
        if (session.Status != GameSessionStatus.Lobby)
            throw new KeyNotFoundException(NotFound);
        Hero hero = await repository.GetActiveHeroForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        ) ?? throw new KeyNotFoundException($"Hero '{request.HeroId}' was not found.");
        if (await ReplayAsync(request, fingerprint, cancellationToken) is { } lateReplay)
            return lateReplay;

        if (LobbyRules.PresentMemberOf(session, request.PlayerId) is not null)
            throw new ConflictException("You are already in this lobby: change your hero instead.");
        Guid? openSessionId = await repository.FindOpenSessionIdForHeroAsync(
            hero.Id,
            cancellationToken
        );
        if (openSessionId is not null)
            throw new HeroAlreadyInSessionException(hero.Id, openSessionId.Value);
        await LobbyRules.EnsureNotSearchingAsync(repository, hero.Id, cancellationToken);
        LobbyRules.EnsureRoomFor(session);
        LobbyRules.EnsureCompatibleLevels(
            session
                .Members.Where(member => member.IsPresent)
                .Select(member => member.Hero)
                .Append(hero)
        );

        DateTimeOffset now = clock.UtcNow;
        // A hero that left this lobby earlier comes back on its old row: the key is (session, hero).
        GameSessionMember? returning = session.Members.SingleOrDefault(member =>
            member.HeroId == hero.Id
        );
        if (returning is not null)
        {
            returning.MemberStatus = GameSessionMemberStatus.Active;
            returning.LeftAt = null;
            returning.JoinedAt = now;
            returning.IsReady = false;
        }
        else
        {
            var member = new GameSessionMember
            {
                SessionId = session.Id,
                HeroId = hero.Id,
                GameSession = session,
                Hero = hero,
                MemberStatus = GameSessionMemberStatus.Active,
                JoinedAt = now,
            };
            session.Members.Add(member);
            repository.AddMember(member);
        }

        GameSessionTransition transition = GameSessionTransitions.RecordWithoutChange(
            repository,
            session,
            cause: "ParticipantJoined",
            actor: "player",
            now
        );
        repository.AddOutboxMessage(
            LobbyEventMessages.Joined(
                session,
                transition,
                request.PlayerId,
                hero.Id,
                isCreator: false,
                request.IdempotencyKey
            )
        );
        repository.AddIdempotencyKey(
            LobbyRules.Key(
                request.IdempotencyKey,
                request.PlayerId,
                Scope,
                fingerprint,
                session.Id,
                now
            )
        );
        return GameSessionSnapshot.From(session);
    }

    private async Task<GameSessionSnapshot?> ReplayAsync(
        JoinLobbyCommand request,
        string fingerprint,
        CancellationToken cancellationToken
    )
    {
        IdempotencyKey? existing = await repository.GetIdempotencyKeyAsync(
            request.IdempotencyKey,
            cancellationToken
        );
        return existing is null
            ? null
            : await GameSessionIdempotency.GetExistingAsync(
                repository,
                existing,
                request.PlayerId,
                Scope,
                fingerprint,
                cancellationToken
            );
    }
}
