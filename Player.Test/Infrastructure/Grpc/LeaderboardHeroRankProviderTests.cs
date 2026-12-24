using FluentAssertions;
using Grpc.Core;
using Leaderboard.Contracts.V1;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Player.Application.Features.MatchmakingUseCase;
using Player.Domain.Entities;
using Player.Infrastructure.Grpc.Clients;
using Player.Infrastructure.Grpc.Configuration;

namespace Player.Test.Infrastructure.Grpc;

public sealed class LeaderboardHeroRankProviderTests
{
    private readonly Hero _hero = new() { Id = Guid.NewGuid(), DungeonLevel = 3 };

    [Theory]
    [InlineData(1, 101, 0)]
    [InlineData(51, 101, 50)]
    [InlineData(101, 101, 100)]
    public async Task ARankedHero_IsPlacedByThePercentileOfItsPosition(
        long rank,
        long ranked,
        int expected
    )
    {
        Mock<LeaderboardRankService.LeaderboardRankServiceClient> client = Client(
            Call(
                new GetHeroRankReply
                {
                    Ranked = true,
                    Rank = rank,
                    RankedHeroes = ranked,
                }
            )
        );

        var value = await Provider(client)
            .GetRankAsync(_hero, TestContext.Current.CancellationToken);

        value.Should().Be(new MatchmakingRank(expected, true));
        client.Verify(service =>
            service.GetHeroRankAsync(
                It.Is<GetHeroRankRequest>(request => request.HeroId == _hero.Id.ToString("D")),
                It.Is<CallOptions>(options => options.Deadline.HasValue)
            )
        );
    }

    [Fact]
    public async Task AHeroNobodyRanked_IsAtTheBottom()
    {
        var client = Client(Call(new GetHeroRankReply { Ranked = false, RankedHeroes = 40 }));

        var value = await Provider(client)
            .GetRankAsync(_hero, TestContext.Current.CancellationToken);

        value.Should().Be(new MatchmakingRank(HeroRankScale.Unranked, false));
    }

    [Theory]
    [InlineData(StatusCode.Unavailable)]
    [InlineData(StatusCode.DeadlineExceeded)]
    [InlineData(StatusCode.Internal)]
    [InlineData(StatusCode.Unimplemented)]
    public async Task WhenLeaderboardCannotAnswer_TheHeroCountsAsUnrankedAndTheSearchGoesOn(
        StatusCode status
    )
    {
        var client = Client(Failing(status));

        var value = await Provider(client)
            .GetRankAsync(_hero, TestContext.Current.CancellationToken);

        value.Should().Be(new MatchmakingRank(HeroRankScale.Unranked, false));
    }

    [Fact]
    public async Task ARefusalOfTheRequestItself_IsNotHidden()
    {
        var client = Client(Failing(StatusCode.InvalidArgument));

        Func<Task> act = () =>
            Provider(client).GetRankAsync(_hero, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<RpcException>();
    }

    private static LeaderboardHeroRankProvider Provider(
        Mock<LeaderboardRankService.LeaderboardRankServiceClient> client
    ) =>
        new(
            client.Object,
            Options.Create(new LeaderboardGrpcClientOptions()),
            NullLogger<LeaderboardHeroRankProvider>.Instance
        );

    private static Mock<LeaderboardRankService.LeaderboardRankServiceClient> Client(
        AsyncUnaryCall<GetHeroRankReply> call
    )
    {
        var client = new Mock<LeaderboardRankService.LeaderboardRankServiceClient>(
            Mock.Of<CallInvoker>()
        );
        client
            .Setup(service =>
                service.GetHeroRankAsync(It.IsAny<GetHeroRankRequest>(), It.IsAny<CallOptions>())
            )
            .Returns(call);
        return client;
    }

    private static AsyncUnaryCall<GetHeroRankReply> Call(GetHeroRankReply reply) =>
        new(
            Task.FromResult(reply),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { }
        );

    private static AsyncUnaryCall<GetHeroRankReply> Failing(StatusCode status) =>
        new(
            Task.FromException<GetHeroRankReply>(new RpcException(new Status(status, "down"))),
            Task.FromResult(new Metadata()),
            () => new Status(status, "down"),
            () => new Metadata(),
            () => { }
        );
}
