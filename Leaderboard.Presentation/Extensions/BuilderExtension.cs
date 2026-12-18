using System.Text.Json.Serialization;
using Leaderboard.Application.Ports;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Presentation.Extensions.LogExtension;
using Leaderboard.Presentation.Middleware;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Templates;

namespace Leaderboard.Presentation.Extensions;

public static class BuilderExtension
{
    private const string ConsoleJsonTemplate =
        """
            { {
                timestamp: @t,
                level: level,
                service: 'leaderboard-backend',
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

    public static WebApplicationBuilder ConfigureApi(this WebApplicationBuilder builder)
    {
        // String enums in HTTP JSON (ADR-0035).
        builder
            .Services.AddControllers()
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter())
            );
        // Internal gRPC for the other services (ADR-GLOB-001), on its own HTTP/2 port.
        builder.Services.AddGrpc();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddOpenApi();
        builder.Services.AddHealthChecks();

        ConfigureLogger(builder);

        builder.Services.AddTransient<ExceptionHandlingMiddleware>();
        builder
            .Services.AddOptions<PlayerApiOptions>()
            .BindConfiguration(PlayerApiOptions.SectionName);
        builder
            .Services.AddHttpClient("PlayerApi", (services, client) =>
            {
                string? address = services
                    .GetRequiredService<IOptions<PlayerApiOptions>>()
                    .Value.BaseAddress;
                if (
                    Uri.TryCreate(address, UriKind.Absolute, out Uri? baseAddress)
                    && baseAddress.Scheme is "http" or "https"
                    && string.IsNullOrEmpty(baseAddress.UserInfo)
                )
                {
                    client.BaseAddress = baseAddress;
                }

                client.Timeout = TimeSpan.FromSeconds(3);
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }
            )
            .AddTypedClient<IPlayerHeroOwnershipClient, PlayerHeroOwnershipClient>()
            .AddTypedClient<PlayerHeroProfilesClient>();

        return builder;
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
}
