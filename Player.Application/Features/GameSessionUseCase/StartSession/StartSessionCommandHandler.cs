using System.Security.Cryptography;
using System.Text;
using MediatR;
using Player.Application.Ports;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.StartSession;

public sealed class StartSessionCommandHandler(
    IGameSessionRepository repository,
    IDungeonClient dungeonClient,
    IClock clock
) : IRequestHandler<StartSessionCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.start";

    public async Task<GameSessionSnapshot> Handle(
        StartSessionCommand request,
        CancellationToken cancellationToken
    )
    {
        string fingerprint = Fingerprint(request.SessionId);
        LobbyCommandPreparation preparation = await LobbyCommandPreparation.CreateAsync(
            repository,
            request.IdempotencyKey,
            request.PlayerId,
            request.SessionId,
            Scope,
            fingerprint,
            "Only the lobby creator can start this session.",
            "This session is no longer ready to start.",
            cancellationToken
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        GameSessionMember[] roster = session.Members.Where(member => member.IsPresent).ToArray();
        int dungeonLevel = MatchmakingGroup.GetDungeonLevel(roster);
        DungeonParticipant[] participants = roster
            .Select(member => new DungeonParticipant(member.HeroId, member.Hero.PlayerId))
            .ToArray();

        DungeonRun run;
        try
        {
            run = await dungeonClient.StartRunAsync(
                new DungeonRunStart(
                    CommandId: request.IdempotencyKey,
                    SessionId: session.Id,
                    RequestedByPlayerId: request.PlayerId,
                    CreatorPlayerId: session.CreatorPlayerId,
                    Participants: participants,
                    DungeonLevel: dungeonLevel,
                    Seed: session.DungeonSeed
                ),
                cancellationToken
            );
        }
        catch (Exception exception) when (IsDungeonUnavailable(exception, cancellationToken))
        {
            throw new InvalidOperationException(
                "Dungeon is unavailable. The lobby remains ready to start.",
                exception
            );
        }

        DateTimeOffset now = clock.UtcNow;
        session.DungeonRunId = run.Id;
        session.DungeonLevel = run.DungeonLevel;
        foreach (GameSessionMember member in roster)
        {
            member.DungeonRunId = run.Id;
            member.DungeonLevelAtStart = member.Hero.DungeonLevel;
        }
        session.DungeonSeed = run.Seed;
        session.StartedAt = now;
        GameSessionTransitions.Apply(
            repository,
            session,
            GameSessionStatus.Active,
            cause: "DungeonRunCreated",
            actor: "dungeon",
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
        return GameSessionSnapshot.From(session);
    }

    private static bool IsDungeonUnavailable(
        Exception exception,
        CancellationToken cancellationToken
    ) =>
        exception is HttpRequestException
        || exception is TimeoutException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static string Fingerprint(Guid sessionId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sessionId.ToString("N"))));
}
