using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Services;
using Player.Presentation.Authentication;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

[Collection(PlayerEndpointCollection.Name)]
public sealed class CurrentPlayerResolverIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task FirstVisit_WhenAnotherRequestCreatesThePlayer_ReturnsTheStoredHandle()
    {
        var token = TestContext.Current.CancellationToken;
        var subject = Guid.NewGuid();
        await using var db = CreateContext();
        await using var otherRequest = CreateContext();
        var winner = NewPlayer(subject, "First");
        otherRequest.Players.Add(winner);

        // Commit between the resolver's lookup and INSERT, independent of request scheduling.
        db.SavingChanges += (_, _) => otherRequest.SaveChanges();
        var resolver = new CurrentPlayerResolver(db, new SystemClock());
        var handle = await resolver.ResolvePublicHandleAsync(Request(subject, "Second"), token);

        handle.Should().Be(winner.PublicHandle);
        db.Players.Local.Should()
            .ContainSingle()
            .Which.PublicHandle.Should()
            .Be(winner.PublicHandle);
        db.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Fact]
    public async Task FirstVisit_WhenAnotherAccountOwnsTheHandle_PropagatesTheConflict()
    {
        var token = TestContext.Current.CancellationToken;
        var subject = Guid.NewGuid();
        await using var db = CreateContext();
        var other = NewPlayer(Guid.NewGuid(), "Other");
        other.PublicHandle = PlayerPublicHandle.Create("Visitor", subject);
        db.Players.Add(other);
        await db.SaveChangesAsync(token);

        var resolver = new CurrentPlayerResolver(db, new SystemClock());
        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            resolver.ResolvePublicHandleAsync(Request(subject, "Visitor"), token)
        );

        error
            .InnerException.Should()
            .BeOfType<PostgresException>()
            .Which.SqlState.Should()
            .Be(PostgresErrorCodes.UniqueViolation);
        (await db.Players.AnyAsync(p => p.ExternalUserId == subject.ToString(), token))
            .Should()
            .BeFalse();
    }

    private PlayerDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<PlayerDbContext>()
                .UseNpgsql(fixture.ConnectionString)
                .Options
        );

    private static DefaultHttpContext Request(Guid subject, string username)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-Id"] = subject.ToString();
        context.Request.Headers["X-Username"] = username;
        return context;
    }

    private static PlayerEntity NewPlayer(Guid id, string name) =>
        new()
        {
            Id = id,
            ExternalUserId = id.ToString(),
            DisplayName = name,
            PublicHandle = PlayerPublicHandle.Create(name, id),
            AccountStatus = "Active",
            CreatedAt = DateTimeOffset.UtcNow,
        };
}
