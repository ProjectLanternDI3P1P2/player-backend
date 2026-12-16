using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Infrastructure.Observability;
using Player.Presentation.Authentication;
using Player.Presentation.Configuration;
using Player.Presentation.Extensions.LogExtension;
using Player.Presentation.Grpc.Interceptors;
using Player.Presentation.Hubs.Filters;
using Player.Presentation.Middleware;
using Serilog;
using Serilog.Templates;
using StackExchange.Redis;

namespace Player.Presentation.Extensions;

public static class BuilderExtension
{
    private const string ConsoleJsonTemplate =
        """
            { {
                timestamp: @t,
                level: level,
                service: 'player-backend',
                origin: 'backend',
                message: @m,
                properties: Rest(),
                exception: if @x is not null then {
                    type: TypeOf(@x),
                    message: Inspect(@x).Message,
                    stack: Inspect(@x).StackTrace
                } else undefined()
            } }
            """ + "\n";

    public const string GameClientCorsPolicy = "GameClient";

    public static WebApplicationBuilder ConfigureApi(this WebApplicationBuilder builder)
    {
        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddOpenApi();
        builder.Services.AddHealthChecks();
        builder
            .Services.AddOptions<StuckSessionsOptions>()
            .BindConfiguration(StuckSessionsOptions.SectionName)
            .Validate(
                options => options.InactivityThresholdMinutes > 0,
                "StuckSessions:InactivityThresholdMinutes must be greater than 0."
            )
            .Validate(
                options => options.MetricRefreshSeconds > 0,
                "StuckSessions:MetricRefreshSeconds must be greater than 0."
            )
            .ValidateOnStart();
        // US-PLAYER-18: only Player's own meter, scraped by Prometheus on the management port.
        builder
            .Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
                metrics.AddMeter(StuckSessionMetrics.MeterName).AddPrometheusExporter()
            );
        builder
            .Services.AddOptions<GameClientCorsOptions>()
            .BindConfiguration(GameClientCorsOptions.SectionName)
            .Validate(HasTrustedOrigins, "Cors:AllowedOrigins must contain valid HTTP(S) origins.")
            .ValidateOnStart();
        builder.Services.AddCors();
        builder.Services.AddSingleton<
            IConfigureOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>,
            GameClientCorsPolicyConfiguration
        >();
        // Gameplay is a Hub concern. REST controllers remain reserved for
        // non-gameplay resources (ADR-GLOB-001 and ADR 0018).
        var signalR = builder.Services.AddSignalR(options =>
            options.AddFilter<SignalRCommandExceptionFilter>()
        );
        string? redisConnectionString = builder.Configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            signalR.AddStackExchangeRedis(redisConnectionString, options =>
                options.Configuration.ChannelPrefix = RedisChannel.Literal("lantern:player:signalr")
            );
        }
        builder.Services.AddGrpc(options =>
        {
            options.Interceptors.Add<CorrelationIdInterceptor>();
            options.Interceptors.Add<GrpcExceptionInterceptor>();
        });

        ConfigureLogger(builder);

        builder.Services.AddTransient<ExceptionHandlingMiddleware>();
        builder.Services.AddTransient<CorrelationIdInterceptor>();
        builder.Services.AddTransient<GrpcExceptionInterceptor>();
        builder.Services.AddTransient<SignalRCommandExceptionFilter>();
        builder.Services.AddScoped<ICurrentPlayerResolver, CurrentPlayerResolver>();
        builder.Services.AddHttpClient();

        return builder;
    }

    public static void EnsureRedisBackplaneConfigured(this WebApplication app)
    {
        if (
            app.Environment.IsProduction()
            && string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Redis"))
        )
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Redis is required in Production for the SignalR backplane."
            );
        }
    }

    private static void ConfigureLogger(WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog(
            (context, loggerConfiguration) =>
            {
                loggerConfiguration
                    .ReadFrom.Configuration(context.Configuration)
                    .Enrich.FromLogContext()
                    .Enrich.With<LowercaseLevelEnricher>()
                    .Enrich.With<SensitiveDataEnricher>()
                    .Destructure.With<IgnoreLoggingDestructuringPolicy>()
                    .WriteTo.Console(new ExpressionTemplate(ConsoleJsonTemplate));
            },
            preserveStaticLogger: true
        );
    }

    private static bool HasTrustedOrigins(GameClientCorsOptions options)
    {
        return options.AllowedOrigins.Length > 0 && options.AllowedOrigins.All(IsTrustedOrigin);
    }

    private static bool IsTrustedOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.GetLeftPart(UriPartial.Authority) == origin.TrimEnd('/');
}
