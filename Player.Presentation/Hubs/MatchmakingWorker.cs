using MediatR;
using Microsoft.AspNetCore.SignalR;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Features.MatchmakingUseCase.FormMatchmakingGroups;
using Player.Domain.Services;

namespace Player.Presentation.Hubs;

/// <summary>
/// Forms the groups of waiting players at a steady pace and tells each one. Every instance runs it;
/// the queue lock lets one pass at a time (see <c>IMatchmakingRepository.TryLockWaitingAsync</c>).
/// </summary>
public sealed class MatchmakingWorker(
    IServiceScopeFactory scopeFactory,
    IHubContext<PlayerHub> hub,
    MatchmakingRules rules,
    ILogger<MatchmakingWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan tick = TimeSpan.FromSeconds(Math.Max(1, rules.TickSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await FormAndAnnounceAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "A matchmaking pass failed; the next one retries.");
            }

            await Task.Delay(tick, stoppingToken);
        }
    }

    public async Task FormAndAnnounceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<FormedMatch> matches;
        await using (AsyncServiceScope scope = scopeFactory.CreateAsyncScope())
        {
            matches = await scope
                .ServiceProvider.GetRequiredService<ISender>()
                .Send<IReadOnlyList<FormedMatch>>(
                    new FormMatchmakingGroupsCommand(),
                    cancellationToken
                );
        }

        foreach (FormedMatch match in matches)
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Matchmaking formed lobby {SessionId} for {PlayerCount} player(s).",
                    match.SessionId,
                    match.PlayerIds.Count
                );
            }
            foreach (Guid playerId in match.PlayerIds)
            {
                await hub
                    .Clients.Group(PlayerHub.PlayerGroupName(playerId))
                    .SendAsync(
                        nameof(MatchFound),
                        new MatchFound(match.SessionId),
                        cancellationToken
                    );
            }
        }
    }
}
