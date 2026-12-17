using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Player.Application.Abstractions;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.RepairStuckSession;
using Player.Domain.Exceptions;
using Player.Presentation.Authentication;
using Player.Presentation.Controllers;
using Player.Presentation.DTO;

namespace Player.Test.Presentation.Controllers;

public sealed class OpsSessionsControllerTests
{
    [Fact]
    public async Task RepairAsync_CommandSucceeds_RecordsOneRepair()
    {
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<RepairStuckSessionResult>(
                    It.IsAny<RepairStuckSessionCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new RepairStuckSessionResult(
                    new GameSessionSnapshot(
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        "Failed",
                        "Solo",
                        [],
                        null,
                        null,
                        "OperatorRepair: x",
                        DateTimeOffset.UtcNow,
                        null,
                        null,
                        DateTimeOffset.UtcNow,
                        false
                    ),
                    "Active",
                    "operator:ops-1",
                    DateTimeOffset.UtcNow
                )
            );
        var metrics = new Mock<IStuckSessionMetrics>();
        OpsSessionsController controller = Controller(sender.Object, metrics.Object);

        IActionResult result = await controller.RepairAsync(
            Guid.NewGuid(),
            new RepairStuckSessionRequest("Dungeon outage"),
            TestContext.Current.CancellationToken
        );

        result.Should().BeOfType<OkObjectResult>();
        metrics.Verify(m => m.RecordRepair(), Times.Once);
        sender.Verify(
            service =>
                service.Send<RepairStuckSessionResult>(
                    It.Is<RepairStuckSessionCommand>(command => command.OperatorUserId == "ops-1"),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task RepairAsync_CommandFails_RecordsNothing()
    {
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<RepairStuckSessionResult>(
                    It.IsAny<RepairStuckSessionCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new ConflictException("Game session is not stuck."));
        var metrics = new Mock<IStuckSessionMetrics>();
        OpsSessionsController controller = Controller(sender.Object, metrics.Object);

        Func<Task> act = () =>
            controller.RepairAsync(
                Guid.NewGuid(),
                new RepairStuckSessionRequest("Dungeon outage"),
                TestContext.Current.CancellationToken
            );

        await act.Should().ThrowAsync<ConflictException>();
        metrics.Verify(m => m.RecordRepair(), Times.Never);
    }

    private static OpsSessionsController Controller(ISender sender, IStuckSessionMetrics metrics)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Items[OperatorIdentity.ItemKey] = "ops-1";
        return new OpsSessionsController(sender, metrics)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
    }
}
