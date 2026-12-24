using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.KickMember;

public sealed class KickMemberCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<KickMemberCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.kick-member";

    public async Task<GameSessionSnapshot> Handle(
        KickMemberCommand request,
        CancellationToken cancellationToken
    )
    {
        string fingerprint = LobbyRules.Fingerprint(
            $"{request.SessionId:N}:{request.TargetPlayerId:N}"
        );
        LobbyCommandPreparation preparation = await LobbyCommandPreparation.CreateAsync(
            repository,
            new LobbyCommandRequest(
                request.IdempotencyKey,
                request.PlayerId,
                request.SessionId,
                Scope,
                fingerprint,
                "Only the lobby owner can remove a member.",
                "The roster is locked after the run starts."
            ),
            cancellationToken
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        if (request.TargetPlayerId == request.PlayerId)
            throw new ConflictException("The owner cannot remove themselves: leave the lobby.");
        GameSessionMember member = LobbyRules.PresentMemberOf(session, request.TargetPlayerId)
            ?? throw new ConflictException("This player is not in the lobby.");

        DateTimeOffset now = clock.UtcNow;
        LobbyRules.Leave(member, now);
        GameSessionTransition transition = GameSessionTransitions.RecordWithoutChange(
            repository,
            session,
            cause: "ParticipantRemoved",
            actor: "player",
            now
        );
        repository.AddOutboxMessage(
            LobbyEventMessages.Left(
                session,
                transition,
                request.TargetPlayerId,
                member.HeroId,
                ParticipantLeaveReason.Removed,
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
}
