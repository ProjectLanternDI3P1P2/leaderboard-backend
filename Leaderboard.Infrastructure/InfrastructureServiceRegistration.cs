using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Ports;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Messaging;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Mongo;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.PipelineBehavior;
using Leaderboard.Infrastructure.Services;
using Leaderboard.Infrastructure.Warehouse;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Player.Contracts.V1;
using Reward.Contracts.V1;

namespace Leaderboard.Infrastructure;

public static class InfrastructureServiceRegistration
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        DatabaseOptions databaseOptions = configuration
            .GetSection(DatabaseOptions.SectionName)
            .Get<DatabaseOptions>()
            ?? new DatabaseOptions();

        var player = configuration
            .GetSection(PlayerGrpcOptions.SectionName)
            .Get<PlayerGrpcOptions>()
            ?? new PlayerGrpcOptions();
        if (player.TimeoutSeconds <= 0)
            throw new InvalidOperationException("Grpc:Player:TimeoutSeconds must be positive.");

        if (player.Address is { } address)
        {
            if (!address.IsAbsoluteUri || address.Scheme is not ("http" or "https"))
                throw new InvalidOperationException(
                    "Grpc:Player:Address must be an absolute HTTP or HTTPS URI."
                );
            services.AddGrpcClient<PlayerIdentityService.PlayerIdentityServiceClient>(options =>
                options.Address = address
            );
            services.AddGrpcClient<PlayerHeroService.PlayerHeroServiceClient>(options =>
                options.Address = address
            );
        }

        if (configuration.GetValue<Uri>("Grpc:Rewards:Address") is { } rewardsAddress)
        {
            if (!rewardsAddress.IsAbsoluteUri || rewardsAddress.Scheme is not ("http" or "https"))
                throw new InvalidOperationException(
                    "Grpc:Rewards:Address must be an absolute HTTP or HTTPS URI."
                );

            services.AddGrpcClient<RewardInventoryService.RewardInventoryServiceClient>(options =>
                options.Address = rewardsAddress
            );
        }

        return services
            .AddSingleton(Options.Create(player))
            .AddTransient<IPlayerIdentityClient, PlayerIdentityClient>()
            .AddTransient<IHeroVisualReader, HeroVisualReader>()
            .AddSingleton(Options.Create(databaseOptions))
            .AddSingleton<IClock, SystemClock>()
            .AddScoped<IHeroRankingQueries, HeroRankingQueries>()
            .AddTransient(typeof(IPipelineBehavior<,>), typeof(CommandTransactionBehavior<,>))
            .AddEfConnection()
            .AddRepositories()
            .AddMongoEventStore(configuration)
            .AddWarehouse(configuration)
            .AddMessaging(configuration);
    }

    private static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        return services.Scan(scan =>
            scan.FromAssembliesOf(typeof(InfrastructureServiceRegistration))
                .AddClasses(classes => classes.Where(c => c.Name.EndsWith("Repository")))
                .AsImplementedInterfaces()
                .WithScopedLifetime()
        );
    }

    private static IServiceCollection AddEfConnection(this IServiceCollection services)
    {
        return services.AddDbContext<LeaderboardDbContext>(
            (serviceProvider, options) =>
            {
                DatabaseOptions databaseOptions = serviceProvider
                    .GetRequiredService<IOptions<DatabaseOptions>>()
                    .Value;
                string connectionString = GetConnectionString(databaseOptions);

                options.UseNpgsql(connectionString);
            }
        );
    }

    private static string GetConnectionString(DatabaseOptions databaseOptions)
    {
        string connectionString = databaseOptions.DefaultConnection
            ?? throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is missing in the configuration."
            );

        if (string.IsNullOrWhiteSpace(databaseOptions.PasswordFile))
        {
            return connectionString;
        }

        if (!File.Exists(databaseOptions.PasswordFile))
        {
            throw new InvalidOperationException(
                $"The database password file '{databaseOptions.PasswordFile}' does not exist."
            );
        }

        string password = File.ReadAllText(databaseOptions.PasswordFile).TrimEnd('\r', '\n');
        if (string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException(
                $"The database password file '{databaseOptions.PasswordFile}' is empty."
            );
        }

        var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Password = password,
        };

        return connectionStringBuilder.ConnectionString;
    }
}
