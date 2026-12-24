using System.Security.Cryptography;
using System.Text;
using MediatR;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.ChangeSessionHero;

public sealed class ChangeSessionHeroCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<ChangeSessionHeroCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.change-hero";

    public async Task<GameSessionSnapshot> Handle(
        ChangeSessionHeroCommand request,
        CancellationToken cancellationToken
    )
    {
        string fingerprint = Fingerprint(request.SessionId, request.HeroId);
        LobbyCommandPreparation preparation = await LobbyCommandPreparation.CreateAsync(
            repository,
            new LobbyCommandRequest(
                request.IdempotencyKey,
                request.PlayerId,
                request.SessionId,
                Scope,
                fingerprint,
                "You are not in this lobby.",
                "The roster is locked after the run starts."
            ),
            cancellationToken,
            ownerOnly: false
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        GameSessionMember currentMember = LobbyRules.PresentMemberOf(session, request.PlayerId)!;

        Hero? hero = await repository.GetActiveHeroForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        );
        if (hero is null)
            throw new KeyNotFoundException($"Hero '{request.HeroId}' was not found.");
        if (hero.Id != currentMember.HeroId)
        {
            Guid? openSessionId = await repository.FindOpenSessionIdForHeroAsync(
                hero.Id,
                cancellationToken
            );
            if (openSessionId is not null)
                throw new HeroAlreadyInSessionException(hero.Id, openSessionId.Value);
            await LobbyRules.EnsureNotSearchingAsync(repository, hero.Id, cancellationToken);
            LobbyRules.EnsureCompatibleLevels(
                session
                    .Members.Where(member => member.IsPresent && member != currentMember)
                    .Select(member => member.Hero)
                    .Append(hero)
            );
        }

        DateTimeOffset now = clock.UtcNow;
        if (hero.Id != currentMember.HeroId)
        {
            repository.RemoveMember(currentMember);
            session.Members.Remove(currentMember);
            var replacement = new GameSessionMember
            {
                SessionId = session.Id,
                HeroId = hero.Id,
                GameSession = session,
                Hero = hero,
                MemberStatus = GameSessionMemberStatus.Active,
                // Changing hero is not leaving: the seniority, which decides who inherits the lobby, stays.
                JoinedAt = currentMember.JoinedAt,
            };
            session.Members.Add(replacement);
            repository.AddMember(replacement);
            GameSessionTransition transition = GameSessionTransitions.RecordWithoutChange(
                repository,
                session,
                cause: "HeroChanged",
                actor: "player",
                now
            );
            repository.AddOutboxMessage(
                StatisticsMessages.LobbyHeroChanged(
                    session,
                    transition,
                    request.PlayerId,
                    currentMember.HeroId,
                    hero.Id
                )
            );
        }

        repository.AddIdempotencyKey(
            new IdempotencyKey
            {
                Key = request.IdempotencyKey,
                PlayerId = request.PlayerId,
                Scope = Scope,
                RequestFingerprint = fingerprint,
                ProducedResourceId = session.Id,
                ExpiresAt = now.AddDays(1),
            }
        );
        return GameSessionSnapshot.From(session);
    }

    private static string Fingerprint(Guid sessionId, Guid heroId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{sessionId:N}:{heroId:N}")));
}
