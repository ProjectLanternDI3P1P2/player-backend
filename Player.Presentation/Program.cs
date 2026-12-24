using Microsoft.EntityFrameworkCore;
using Player.Application;
using Player.Infrastructure;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Persistence.Seeding;
using Player.Presentation.Extensions;

bool migrateOnly = args.Contains("--migrate", StringComparer.Ordinal);
bool importStatistics = args.Contains("--backfill-statistics", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(
    args.Where(argument => argument is not ("--migrate" or "--backfill-statistics")).ToArray()
);

builder.ConfigureApi();

builder.Services.AddInfrastructureServices(builder.Configuration).AddApplicationServices();

var app = builder.Build();

if (migrateOnly || importStatistics)
{
    await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
    {
        PlayerDbContext database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        if (!database.Database.GetMigrations().Any())
        {
            throw new InvalidOperationException(
                "No database migrations are packaged in this image."
            );
        }

        await database.Database.MigrateAsync();
        if (importStatistics)
        {
            int count = await StatisticsBackfill.RunAsync(
                database,
                app.Lifetime.ApplicationStopping
            );
            app.Logger.LogInformation("Stored {Count} historical statistics messages.", count);
        }
    }
    app.Logger.LogInformation("Database migrations completed; exiting without starting the API.");
    await app.DisposeAsync();
    return;
}

app.EnsureRedisBackplaneConfigured();

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateAndSeedDevelopmentDataAsync();
}

app.ConfigureStart();

await app.RunAsync();
