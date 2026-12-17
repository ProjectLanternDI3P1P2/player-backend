using Player.Presentation.Hubs;
using Player.Presentation.Middleware;
using Scalar.AspNetCore;

namespace Player.Presentation.Extensions;

public static class ApplicationExtension
{
    public const int ManagementPort = 8082;

    public static WebApplication ConfigureStart(this WebApplication app)
    {
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.UseCors(BuilderExtension.GameClientCorsPolicy);

        if (!app.Environment.IsDevelopment())
        {
            app.UseHttpsRedirection();
        }

        app.MapControllers();
        app.MapHub<PlayerHub>("/hubs/player");
        app.MapGrpcServices();
        app.MapHealthChecks("/health/live");
        app.MapHealthChecks("/health/ready");
        // Prometheus scrapes the management port only, never 8080 (public) or 8081 (gRPC).
        app.MapPrometheusScrapingEndpoint().RequireHost($"*:{ManagementPort}");

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.MapScalarApiReference(opt =>
            {
                opt.Title = "Player API";
                opt.Theme = ScalarTheme.DeepSpace;
                opt.AddApiKeyAuthentication("UserId", scheme => scheme.WithName("X-User-Id"));
                opt.EnablePersistentAuthentication();
            });
        }

        return app;
    }
}
