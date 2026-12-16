using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Player.Application.Abstractions;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Repositories;
using Player.Domain.Services;
using Player.Infrastructure.Observability;

namespace Player.Test.Infrastructure.Observability;

public sealed class StuckSessionMetricsWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<IGameSessionRepository> _repository = new();
    private readonly Mock<IStuckSessionMetrics> _metrics = new();

    [Fact]
    public async Task RefreshAsync_CountsSessionsInactiveSinceTheThreshold_PublishesTheCount()
    {
        _repository
            .Setup(repository =>
                repository.CountStuckSessionsAsync(
                    Now.AddMinutes(-30),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(3);
        StuckSessionMetricsWorker worker = CreateWorker();

        await worker.RefreshAsync(TestContext.Current.CancellationToken);

        _metrics.Verify(metrics => metrics.SetStuckSessionCount(3L), Times.Once);
    }

    [Fact]
    public async Task RefreshAsync_WhenTheDatabaseFails_KeepsTheLastValueWithoutThrowing()
    {
        _repository
            .Setup(repository =>
                repository.CountStuckSessionsAsync(
                    It.IsAny<DateTimeOffset>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("Database unavailable."));
        StuckSessionMetricsWorker worker = CreateWorker();

        Func<Task> refresh = () => worker.RefreshAsync(TestContext.Current.CancellationToken);

        await refresh.Should().NotThrowAsync();
        _metrics.Verify(metrics => metrics.SetStuckSessionCount(It.IsAny<long>()), Times.Never);
    }

    private StuckSessionMetricsWorker CreateWorker()
    {
        ServiceProvider services = new ServiceCollection()
            .AddScoped(_ => _repository.Object)
            .BuildServiceProvider();

        return new StuckSessionMetricsWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            _metrics.Object,
            Options.Create(
                new StuckSessionsOptions
                {
                    InactivityThresholdMinutes = 30,
                    MetricRefreshSeconds = 60,
                }
            ),
            Mock.Of<IClock>(clock => clock.UtcNow == Now),
            NullLogger<StuckSessionMetricsWorker>.Instance
        );
    }
}
