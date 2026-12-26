using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Player.Application.Features.GameSessionUseCase;
using Player.Domain.Services;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Services;
using Player.Presentation.Extensions;
using Player.Presentation.Grpc.Clients;
using Reward.Contracts.V1;
using StackExchange.Redis;

namespace Player.Test.Presentation.Extensions;

public sealed class BuilderExtensionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task EnsureRedisBackplaneConfigured_ProductionWithoutRedis_RefusesApiStartup(
        string? connectionString
    )
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Production, connectionString);
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        Action validate = () => app.EnsureRedisBackplaneConfigured();

        validate
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("ConnectionStrings:Redis is required in Production*");
    }

    [Fact]
    public async Task ConfigureApi_ProductionWithRedis_RegistersThePlayerBackplane()
    {
        WebApplicationBuilder builder = CreateBuilder(
            Environments.Production,
            "redis:6379,abortConnect=false"
        );
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        app.EnsureRedisBackplaneConfigured();

        GetHubLifetimeManagerType(builder).Should().Be(typeof(RedisHubLifetimeManager<>));
        ConfigurationOptions redis = app
            .Services.GetRequiredService<IOptions<RedisOptions>>()
            .Value.Configuration;
        redis.ChannelPrefix.Should().Be(RedisChannel.Literal("lantern:player:signalr"));
        redis.EndPoints.Should().ContainSingle().Which.Should().Be(new DnsEndPoint("redis", 6379));
        redis.AbortOnConnectFail.Should().BeFalse();
    }

    [Fact]
    public async Task ConfigureApi_DevelopmentWithoutRedis_UsesTheInProcessHubLifetimeManager()
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Development, null);
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        app.EnsureRedisBackplaneConfigured();

        GetHubLifetimeManagerType(builder).Should().Be(typeof(DefaultHubLifetimeManager<>));
    }

    [Theory]
    [InlineData("http://reward:8081")]
    [InlineData("https://reward:8443")]
    public async Task ConfigureApi_WithRewardsAddress_RegistersTheInventoryClient(string address)
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Development, null);
        builder.Configuration["Grpc:Rewards:Address"] = address;
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        app.Services.GetService<RewardInventoryService.RewardInventoryServiceClient>()
            .Should()
            .NotBeNull();
        app.Services.GetService<LobbyEquipmentReader>().Should().NotBeNull();
    }

    [Theory]
    [InlineData("reward/inventory")]
    [InlineData("ftp://reward:8081")]
    public void ConfigureApi_WithInvalidRewardsAddress_RefusesApiStartup(string address)
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Development, null);
        builder.Configuration["Grpc:Rewards:Address"] = address;

        Action configure = () => builder.ConfigureApi();

        configure
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("Grpc:Rewards:Address must be an absolute HTTP or HTTPS URI.");
    }

    [Fact]
    public async Task ConfigureApi_WithoutRewardsAddress_KeepsTheLobbyHeroAvailable()
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Development, null);
        builder.Configuration["Grpc:Rewards:Address"] = null;
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();
        var hero = new SessionHero(Guid.NewGuid(), "Merlin", "mage", 1);

        var result = await app
            .Services.GetRequiredService<LobbyEquipmentReader>()
            .ReadAsync(hero, TestContext.Current.CancellationToken);

        result.Should().Be(hero);
    }

    private static Type? GetHubLifetimeManagerType(WebApplicationBuilder builder) =>
        builder
            .Services.Last(service => service.ServiceType == typeof(HubLifetimeManager<>))
            .ImplementationType;

    private static WebApplicationBuilder CreateBuilder(string environment, string? connectionString)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environment }
        );
        builder.Configuration["ConnectionStrings:Redis"] = connectionString;
        builder.Services.AddDbContext<PlayerDbContext>();
        builder.Services.AddSingleton<IClock, SystemClock>();
        return builder;
    }
}
