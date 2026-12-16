using FluentAssertions;
using Leaderboard.Application.Ports;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Messaging;
using Leaderboard.Infrastructure.Persistence.Mongo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Player.Contracts.V1;

namespace Leaderboard.Test.Persistence;

public sealed class ServiceRegistrationTests
{
    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value))
            .Build();

    [Fact]
    public void PlayerIdentity_ResolvesTheConfiguredGrpcClientAndDeadline()
    {
        const string address = "https://player.test:8443";
        var configuration = Configuration(
            ("Grpc:Player:Address", address),
            ("Grpc:Player:TimeoutSeconds", "12")
        );
        using var provider = new ServiceCollection()
            .AddInfrastructureServices(configuration)
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<PlayerGrpcOptions>>().Value;
        options.TimeoutSeconds.Should().Be(12);
        options.Address.Should().Be(new Uri(address));
        provider
            .GetRequiredService<PlayerIdentityService.PlayerIdentityServiceClient>()
            .Should()
            .NotBeNull();
        provider
            .GetRequiredService<IPlayerIdentityClient>()
            .Should()
            .BeOfType<PlayerIdentityClient>();
    }

    [Fact]
    public async Task PlayerIdentity_WithoutAnEndpointResolvesTheAdapterButSkipsGrpc()
    {
        using var provider = new ServiceCollection()
            .AddInfrastructureServices(Configuration())
            .BuildServiceProvider();

        provider.GetService<PlayerIdentityService.PlayerIdentityServiceClient>().Should().BeNull();
        var client = provider.GetRequiredService<IPlayerIdentityClient>();
        var result = await client.ResolveAsync(
            "test-subject",
            TestContext.Current.CancellationToken
        );

        result.Should().Be(new PlayerIdentity(false, null));
    }

    [Theory]
    [InlineData("Grpc:Player:TimeoutSeconds", "0")]
    [InlineData("Grpc:Player:TimeoutSeconds", "-1")]
    [InlineData("Grpc:Player:Address", "relative/path")]
    [InlineData("Grpc:Player:Address", "file:///player")]
    public void PlayerIdentity_RejectsInvalidConfiguration(string key, string value)
    {
        Action register = () =>
            new ServiceCollection().AddInfrastructureServices(Configuration((key, value)));

        register.Should().Throw<InvalidOperationException>().WithMessage($"*{key}*");
    }

    [Fact]
    public void AddMongoEventStore_UsesTheConnectionStringsEntry()
    {
        var services = new ServiceCollection()
            .AddOptions()
            .AddSingleton(NullLogger<MongoRawEventStore>.Instance);

        services.AddMongoEventStore(
            Configuration(
                ("ConnectionStrings:Mongo", "mongodb://mongo-host:27018/?directConnection=true")
            )
        );
        using ServiceProvider provider = services.BuildServiceProvider();

        provider
            .GetRequiredService<IOptions<MongoOptions>>()
            .Value.ConnectionString.Should()
            .Be("mongodb://mongo-host:27018/?directConnection=true");
        provider.GetRequiredService<IRawEventStore>().Should().BeOfType<MongoRawEventStore>();
    }

    [Fact]
    public void AddMongoEventStore_KeepsTheDefaultsWithoutConfiguration()
    {
        var services = new ServiceCollection().AddMongoEventStore(Configuration());
        using ServiceProvider provider = services.BuildServiceProvider();

        MongoOptions options = provider.GetRequiredService<IOptions<MongoOptions>>().Value;

        options.DatabaseName.Should().Be("progression_lake");
        options.CollectionName.Should().Be("raw_events");
    }

    [Fact]
    public void AddMongoEventStore_RejectsAnEmptyCollectionName()
    {
        Action register = () =>
            new ServiceCollection().AddMongoEventStore(
                Configuration(("Mongo:CollectionName", " "))
            );

        register
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("*Mongo:ConnectionString*");
    }

    [Fact]
    public void AddMessaging_RegistersTheConsumerOnlyWhenEnabled()
    {
        var enabled = new ServiceCollection().AddMessaging(
            Configuration(
                ("RabbitMq:Enabled", "true"),
                ("RabbitMq:Password", Guid.NewGuid().ToString("N")),
                ("RawEventConsumer:Enabled", "true")
            )
        );
        var disabled = new ServiceCollection().AddMessaging(Configuration());

        enabled.Should().Contain(d => d.ImplementationType == typeof(RabbitMqRawEventConsumer));
        disabled.Should().NotContain(d => d.ServiceType == typeof(IHostedService));
    }

    [Fact]
    public void AddMessaging_EnabledConsumer_ResolvesWithItsDependencies()
    {
        IConfiguration configuration = Configuration(
            ("RabbitMq:Enabled", "true"),
            ("RabbitMq:Password", Guid.NewGuid().ToString("N")),
            ("RawEventConsumer:Enabled", "true")
        );
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IClock>(new Mock<IClock>().Object)
            .AddMongoEventStore(configuration)
            .AddMessaging(configuration);

        using ServiceProvider provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );

        provider
            .GetServices<IHostedService>()
            .Should()
            .ContainSingle(service => service is RabbitMqRawEventConsumer);
    }

    [Fact]
    public void AddMessaging_RejectsTheConsumerWithoutTheBroker()
    {
        Action register = () =>
            new ServiceCollection().AddMessaging(
                Configuration(("RawEventConsumer:Enabled", "true"))
            );

        register
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("*requires RabbitMq:Enabled*");
    }

    [Fact]
    public void AddMessaging_RejectsAnEnabledBrokerWithoutCredentials()
    {
        Action register = () =>
            new ServiceCollection().AddMessaging(Configuration(("RabbitMq:Enabled", "true")));

        register.Should().Throw<InvalidOperationException>().WithMessage("*RabbitMq:Password*");
    }

    [Theory]
    [InlineData("RawEventConsumer:BatchSize", "0")]
    [InlineData("RawEventConsumer:MaxAttempts", "0")]
    [InlineData("RawEventConsumer:QueueName", " ")]
    public void AddMessaging_RejectsInvalidConsumerSettings(string key, string value)
    {
        Action register = () =>
            new ServiceCollection().AddMessaging(
                Configuration(
                    ("RabbitMq:Enabled", "true"),
                    ("RabbitMq:Password", Guid.NewGuid().ToString("N")),
                    ("RawEventConsumer:Enabled", "true"),
                    (key, value)
                )
            );

        register.Should().Throw<InvalidOperationException>().WithMessage("*RawEventConsumer*");
    }
}
