using System.Security.Cryptography;
using System.Text;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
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
    private const string ParticipantJoinedEventType = "player.game-session-participant-joined";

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

        DateTimeOffset now = clock.UtcNow;
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = request.PlayerId,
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
        repository.AddOutboxMessage(CreateParticipantJoinedMessage(session, transition, request));
        return GameSessionSnapshot.From(session);
    }

    private static OutboxMessage CreateParticipantJoinedMessage(
        GameSession session,
        GameSessionTransition transition,
        CreateSoloLobbyCommand request
    )
    {
        Guid messageId = Guid.NewGuid();
        var envelope = new GameEventEnvelope
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            TransactionId = transition.Id.ToString("D"),
            ProducerSquad = ProducerSquad.Player,
            EventType = ParticipantJoinedEventType,
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(transition.OccurredAt),
            CorrelationId = session.Id.ToString("D"),
            CausationId = request.IdempotencyKey.ToString("D"),
            ParticipantJoined = new ParticipantJoined
            {
                GameSessionId = session.Id.ToString("D"),
                Actor = new Actor
                {
                    PlayerId = request.PlayerId.ToString("D"),
                    HeroId = request.HeroId.ToString("D"),
                },
                IsCreator = true,
            },
        };
        IReadOnlyList<string> errors = GameEventContract.Validate(envelope);
        if (errors.Count != 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }

        return new OutboxMessage
        {
            MessageId = messageId,
            TransactionId = transition.Id,
            RoutingKey = $"{envelope.EventType}.v{envelope.EventVersion}",
            OccurredAt = transition.OccurredAt,
            Body = envelope.ToByteArray(),
        };
    }

    private static string? NormalizeSeed(string? seed) =>
        string.IsNullOrWhiteSpace(seed) ? null : seed.Trim().ToUpperInvariant();

    private static string Fingerprint(Guid heroId, string? dungeonSeed) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{heroId:N}:{dungeonSeed ?? string.Empty}"))
        );
}
