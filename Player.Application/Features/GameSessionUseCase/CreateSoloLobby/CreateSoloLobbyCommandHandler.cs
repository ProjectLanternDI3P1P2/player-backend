using System.Security.Cryptography;
using System.Text;
using MediatR;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.CreateSoloLobby;

public sealed class CreateSoloLobbyCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<CreateSoloLobbyCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.create-solo-lobby";

    public async Task<GameSessionSnapshot> Handle(
        CreateSoloLobbyCommand request,
        CancellationToken cancellationToken
    )
    {
        string? dungeonSeed = NormalizeSeed(request.DungeonSeed);
        string fingerprint = Fingerprint(request.HeroId, dungeonSeed);
        IdempotencyKey? existing = await repository.GetIdempotencyKeyAsync(
            request.IdempotencyKey,
            cancellationToken
        );
        if (existing is not null)
            return await GameSessionIdempotency.GetExistingAsync(
                repository,
                existing,
                request.PlayerId,
                Scope,
                fingerprint,
                cancellationToken
            );

        Hero? hero = await repository.GetActiveHeroForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        );
        if (hero is null)
            throw new KeyNotFoundException($"Hero '{request.HeroId}' was not found.");

        existing = await repository.GetIdempotencyKeyAsync(
            request.IdempotencyKey,
            cancellationToken
        );
        if (existing is not null)
            return await GameSessionIdempotency.GetExistingAsync(
                repository,
                existing,
                request.PlayerId,
                Scope,
                fingerprint,
                cancellationToken
            );

        Guid? openSessionId = await repository.FindOpenSessionIdForHeroAsync(
            hero.Id,
            cancellationToken
        );
        if (openSessionId is not null)
            throw new HeroAlreadyInSessionException(hero.Id, openSessionId.Value);
        await LobbyRules.EnsureNotSearchingAsync(repository, hero.Id, cancellationToken);

        DateTimeOffset now = clock.UtcNow;
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = request.PlayerId,
            OwnerPlayerId = request.PlayerId,
            InviteCode = InviteCode.New(),
            Status = GameSessionStatus.None,
            CreatedAt = now,
            Mode = "Solo",
            DungeonSeed = dungeonSeed,
            Members =
            [
                new GameSessionMember
                {
                    HeroId = hero.Id,
                    Hero = hero,
                    MemberStatus = GameSessionMemberStatus.Active,
                    JoinedAt = now,
                },
            ],
        };
        repository.Add(session);
        GameSessionTransition transition = GameSessionTransitions.Apply(
            repository,
            session,
            GameSessionStatus.Lobby,
            cause: "LobbyCreated",
            actor: "player",
            now
        );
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
        repository.AddOutboxMessage(
            LobbyEventMessages.Joined(
                session,
                transition,
                request.PlayerId,
                request.HeroId,
                isCreator: true,
                request.IdempotencyKey
            )
        );
        return GameSessionSnapshot.From(session);
    }

    private static string? NormalizeSeed(string? seed) =>
        string.IsNullOrWhiteSpace(seed) ? null : seed.Trim().ToUpperInvariant();

    private static string Fingerprint(Guid heroId, string? dungeonSeed) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{heroId:N}:{dungeonSeed ?? string.Empty}"))
        );
}
