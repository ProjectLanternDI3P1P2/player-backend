using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Player.Application.Features.PlayerUseCase.DeleteAccount;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;

namespace Player.Infrastructure.Services;

public sealed class AccountIdentityDeletionWorker(
    IServiceScopeFactory scopes,
    ILogger<AccountIdentityDeletionWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RetryPendingAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Account identity deletion retry failed");
            }
        }
    }

    internal async Task RetryPendingAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var deletion = scope.ServiceProvider.GetRequiredService<IAccountIdentityDeletion>();
        if (!deletion.IsConfigured)
            return;

        var db = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        var subjects = await db
            .Players.AsNoTracking()
            .Where(player =>
                player.AccountStatus == DeletedAccount.Status
                && player.AnonymizedAt != null
                && player.ExternalUserId != null
                && !player.ExternalUserId.StartsWith(DeletedAccount.SubjectMarkerPrefix)
            )
            .OrderBy(player => player.AnonymizedAt)
            .Select(player => player.ExternalUserId!)
            .ToListAsync(token);
        foreach (string subject in subjects)
        {
            try
            {
                await deletion.CompleteAsync(subject, token);
            }
            catch (HttpRequestException exception)
            {
                logger.LogWarning(exception, "Keycloak account deletion is still pending");
            }
        }
    }
}
