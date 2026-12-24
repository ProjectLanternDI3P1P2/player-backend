using System.Security.Cryptography;
using System.Text;
using MediatR;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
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
            new LobbyCommandRequest(
                request.IdempotencyKey,
                request.PlayerId,
                request.SessionId,
                Scope,
                fingerprint,
                "Only the lobby owner can start this session.",
                "This session is no longer ready to start."
            ),
            cancellationToken
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        GameSessionMember[] roster = session.Members.Where(member => member.IsPresent).ToArray();
        if (roster.Any(member => member.Hero.PlayerId != session.OwnerPlayerId && !member.IsReady))
            throw new ConflictException("Every member must be ready.");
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
                    // Dungeon knows one authority: whoever owns the lobby when it starts.
                    CreatorPlayerId: session.OwnerPlayerId,
                    Participants: participants,
                    DungeonLevel: dungeonLevel,
                    Seed: session.DungeonSeed,
                    Roster: roster
                        .Select(member => new DungeonHeroSnapshot(
                            member.HeroId,
                            member.Hero.ClassCode.ToLowerInvariant(),
                            member.Hero.DungeonLevel,
                            member.Hero.Level
                        ))
                        .ToArray(),
                    MatchmakingGroupId: session.MatchmakingGroupId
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
        session.Mode = roster.Length > 1 ? "Party" : "Solo";
        session.StartedAt = now;
        GameSessionTransition transition = GameSessionTransitions.Apply(
            repository,
            session,
            GameSessionStatus.Active,
            cause: "DungeonRunCreated",
            actor: "dungeon",
            now
        );
        repository.AddOutboxMessage(StatisticsMessages.LobbyClosed(session, transition));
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
