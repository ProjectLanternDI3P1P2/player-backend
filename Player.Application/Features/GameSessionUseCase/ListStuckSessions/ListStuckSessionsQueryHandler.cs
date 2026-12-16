using MediatR;
using Microsoft.Extensions.Options;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.ListStuckSessions;

public sealed class ListStuckSessionsQueryHandler(
    IGameSessionRepository repository,
    IClock clock,
    IOptions<StuckSessionsOptions> options
) : IRequestHandler<ListStuckSessionsQuery, StuckSessionReport>
{
    public const int MaxListedSessions = 500;

    public async Task<StuckSessionReport> Handle(
        ListStuckSessionsQuery request,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = clock.UtcNow;
        StuckSessionsOptions settings = options.Value;
        DateTimeOffset inactiveSince = StuckSessionRules.InactiveSince(now, settings);
        int totalCount = await repository.CountStuckSessionsAsync(inactiveSince, cancellationToken);
        IReadOnlyList<GameSession> sessions = await repository.ListStuckSessionsAsync(
            inactiveSince,
            MaxListedSessions,
            cancellationToken
        );
        return new StuckSessionReport(
            now,
            settings.InactivityThresholdMinutes,
            totalCount,
            sessions.Select(session => StuckSessionSummary.From(session, now)).ToArray()
        );
    }
}
