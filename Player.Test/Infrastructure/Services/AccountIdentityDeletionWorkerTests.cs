using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Player.Application.Features.PlayerUseCase.DeleteAccount;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Services;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Infrastructure.Services;

public sealed class AccountIdentityDeletionWorkerTests
{
    [Fact]
    public async Task RetryPendingAsync_ContinuesAfterHttpFailureAndSkipsCompletedOrActiveAccounts()
    {
        var token = TestContext.Current.CancellationToken;
        var first = Guid.NewGuid().ToString();
        var second = Guid.NewGuid().ToString();
        var attempts = new List<string>();
        var deletion = new Mock<IAccountIdentityDeletion>();
        deletion.SetupGet(service => service.IsConfigured).Returns(true);
        deletion
            .Setup(service => service.CompleteAsync(It.IsAny<string>(), token))
            .Callback<string, CancellationToken>((subject, _) => attempts.Add(subject))
            .Returns<string, CancellationToken>(
                (subject, _) =>
                    subject == first
                        ? Task.FromException(new HttpRequestException("Keycloak unavailable"))
                        : Task.CompletedTask
            );

        var database = Guid.NewGuid().ToString();
        await using var services = new ServiceCollection()
            .AddDbContext<PlayerDbContext>(options => options.UseInMemoryDatabase(database))
            .AddSingleton(deletion.Object)
            .BuildServiceProvider();
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
            var now = DateTimeOffset.UtcNow;
            db.Players.AddRange(
                Account(second, now),
                Account(DeletedAccount.SubjectMarker(Guid.NewGuid().ToString()), now),
                Account(first, now.AddMinutes(-1)),
                Account(Guid.NewGuid().ToString(), null),
                Account(null, now),
                Account(Guid.NewGuid().ToString(), now, "Active")
            );
            await db.SaveChangesAsync(token);
        }

        using var worker = new AccountIdentityDeletionWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AccountIdentityDeletionWorker>.Instance
        );
        await worker.RetryPendingAsync(token);

        attempts.Should().Equal(first, second);
    }

    [Fact]
    public async Task RetryPendingAsync_WithoutConfigurationDoesNotAccessTheDatabase()
    {
        var deletion = new Mock<IAccountIdentityDeletion>();
        deletion.SetupGet(service => service.IsConfigured).Returns(false);
        await using var services = new ServiceCollection()
            .AddSingleton(deletion.Object)
            .BuildServiceProvider();
        using var worker = new AccountIdentityDeletionWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AccountIdentityDeletionWorker>.Instance
        );

        await worker.RetryPendingAsync(TestContext.Current.CancellationToken);

        deletion.VerifyGet(service => service.IsConfigured, Times.Once);
        deletion.VerifyNoOtherCalls();
    }

    private static PlayerEntity Account(
        string? subject,
        DateTimeOffset? anonymizedAt,
        string status = DeletedAccount.Status
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            ExternalUserId = subject,
            AccountStatus = status,
            AnonymizedAt = anonymizedAt,
        };
}
