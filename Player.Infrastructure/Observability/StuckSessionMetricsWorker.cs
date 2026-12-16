using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Abstractions;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Infrastructure.Observability;

/// <summary>
/// Refreshes the stuck session gauge from the database. Every replica counts the same global
/// rows: aggregate player_sessions_stuck with max(), not sum().
/// </summary>
public sealed class StuckSessionMetricsWorker(
    IServiceScopeFactory scopeFactory,
    IStuckSessionMetrics metrics,
    IOptions<StuckSessionsOptions> options,
    IClock clock,
    ILogger<StuckSessionMetricsWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan interval = TimeSpan.FromSeconds(options.Value.MetricRefreshSeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            await RefreshAsync(stoppingToken);
            await Task.Delay(interval, stoppingToken);
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            IGameSessionRepository repository =
                scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
            DateTimeOffset inactiveSince = StuckSessionRules.InactiveSince(
                clock.UtcNow,
                options.Value
            );
            int count = await repository.CountStuckSessionsAsync(inactiveSince, cancellationToken);
            metrics.SetStuckSessionCount(count);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The gauge keeps its last value; the absent/stale alert covers a long outage.
            logger.LogWarning(exception, "Refreshing the stuck game session metric failed");
        }
    }
}
