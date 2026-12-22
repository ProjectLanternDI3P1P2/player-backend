using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.LeaveLobby;

public sealed class LeaveLobbyCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<LeaveLobbyCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.leave-lobby";

    public async Task<GameSessionSnapshot> Handle(
        LeaveLobbyCommand request,
        CancellationToken cancellationToken
    )
    {
        string fingerprint = LobbyRules.Fingerprint(request.SessionId.ToString("N"));
        LobbyCommandPreparation preparation = await LobbyCommandPreparation.CreateAsync(
            repository,
            new LobbyCommandRequest(
                request.IdempotencyKey,
                request.PlayerId,
                request.SessionId,
                Scope,
                fingerprint,
                "You are not in this lobby.",
                "The roster is locked after the run starts: abandon the run instead."
            ),
            cancellationToken,
            ownerOnly: false
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        GameSessionMember member = LobbyRules.PresentMemberOf(session, request.PlayerId)!;
        DateTimeOffset now = clock.UtcNow;
        LobbyRules.Leave(member, now);
        GameSessionTransition transition = GameSessionTransitions.RecordWithoutChange(
            repository,
            session,
            cause: "ParticipantLeft",
            actor: "player",
            now
        );
        repository.AddOutboxMessage(
            LobbyEventMessages.Left(
                session,
                transition,
                request.PlayerId,
                member.HeroId,
                ParticipantLeaveReason.Voluntary,
                request.IdempotencyKey
            )
        );
        LobbyRules.HandOverOrClose(repository, session, request.PlayerId, now);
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
}
