using Dungeon.Contracts.V1;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Ports;
using Player.Infrastructure.Grpc.Clients;
using Player.Infrastructure.Grpc.Configuration;
using Player.Infrastructure.Grpc.Rank.V1;

namespace Player.Infrastructure.Grpc;

public static class GrpcServiceRegistration
{
    public static IServiceCollection AddGrpcConfiguration(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        DungeonGrpcClientOptions dungeonGrpcClientOptions = configuration
            .GetSection(DungeonGrpcClientOptions.SectionName)
            .Get<DungeonGrpcClientOptions>()
            ?? new DungeonGrpcClientOptions();

        ValidateDungeonGrpcClientOptions(dungeonGrpcClientOptions);
        LeaderboardGrpcClientOptions leaderboardOptions = configuration
            .GetSection(LeaderboardGrpcClientOptions.SectionName)
            .Get<LeaderboardGrpcClientOptions>()
            ?? new LeaderboardGrpcClientOptions();
        if (
            !Uri.TryCreate(leaderboardOptions.Address, UriKind.Absolute, out _)
            || leaderboardOptions.TimeoutSeconds <= 0
        )
        {
            throw new InvalidOperationException(
                "Grpc:Leaderboard needs an absolute Address and a positive TimeoutSeconds."
            );
        }

        services
            .AddSingleton(Options.Create(leaderboardOptions))
            .AddGrpcClient<LeaderboardRankService.LeaderboardRankServiceClient>(options =>
                options.Address = new Uri(leaderboardOptions.Address)
            );
        services.AddScoped<IHeroRankProvider, LeaderboardHeroRankProvider>();

        return services
            .AddSingleton(Options.Create(dungeonGrpcClientOptions))
            .AddGrpcClient<DungeonRunService.DungeonRunServiceClient>(options =>
                options.Address = new Uri(dungeonGrpcClientOptions.Address)
            )
            .Services.AddScoped<IDungeonClient, DungeonGrpcClient>()
            .AddScoped<IDungeonRunAbandoner, DungeonGrpcClient>();
    }

    private static void ValidateDungeonGrpcClientOptions(DungeonGrpcClientOptions options)
    {
        if (!Uri.TryCreate(options.Address, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Grpc:Dungeon:Address must be an absolute URI.");
        }

        if (options.TimeoutSeconds <= 0)
        {
            throw new InvalidOperationException(
                "Grpc:Dungeon:TimeoutSeconds must be greater than zero."
            );
        }
    }
}
