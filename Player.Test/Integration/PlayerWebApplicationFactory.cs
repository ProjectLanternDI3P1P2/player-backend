using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Ports;
using Player.Infrastructure.Persistence;

namespace Player.Test.Integration;

public sealed class PlayerWebApplicationFactory(
    string connectionString,
    string environment = "Testing"
) : WebApplicationFactory<Program>
{
    private IDungeonClient dungeonClient = new UnavailableDungeonClient();

    public void SetDungeonClient(IDungeonClient client)
    {
        dungeonClient = client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString,
                    ["RabbitMq:Enabled"] = "false",
                    // The tests run the passes themselves, one at a time.
                    ["Matchmaking:Enabled"] = "false",
                    ["Cors:AllowedOrigins:0"] = "http://localhost:3000",
                }
            )
        );
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<PlayerDbContext>>();
            services.RemoveAll<PlayerDbContext>();
            services.RemoveAll<IOptions<DatabaseOptions>>();
            services.AddSingleton<IOptions<DatabaseOptions>>(
                Options.Create(new DatabaseOptions { DefaultConnection = connectionString })
            );
            services.AddDbContext<PlayerDbContext>(options => options.UseNpgsql(connectionString));
            // No Leaderboard in these tests: the rank is the dungeon level.
            services.RemoveAll<IHeroRankProvider>();
            services.AddScoped<IHeroRankProvider, DungeonLevelHeroRankProvider>();
            services.RemoveAll<IDungeonClient>();
            services.AddSingleton<IDungeonClient>(new DelegatingDungeonClient(() => dungeonClient));
        });
    }

    private sealed class UnavailableDungeonClient : IDungeonClient
    {
        public Task<DungeonRun> StartRunAsync(
            DungeonRunStart start,
            CancellationToken cancellationToken
        ) => Task.FromException<DungeonRun>(new HttpRequestException());
    }

    private sealed class DelegatingDungeonClient(Func<IDungeonClient> current) : IDungeonClient
    {
        public Task<DungeonRun> StartRunAsync(
            DungeonRunStart start,
            CancellationToken cancellationToken
        ) => current().StartRunAsync(start, cancellationToken);
    }
}
