using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using ShopFloor.Contracts;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

[assembly: AssemblyFixture(typeof(ShopFloor.Api.IntegrationTests.ShopFloorApiFactory))]

namespace ShopFloor.Api.IntegrationTests;

/// <summary>
/// Starts the API against real PostgreSQL and RabbitMQ instances running in Docker containers.
/// The containers are shared by all tests in the assembly.
/// </summary>
public sealed class ShopFloorApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder("rabbitmq:4-alpine").Build();

    private IConnection? _brokerConnection;

    /// <summary>The tests' own connection to RabbitMQ, separate from the one the API uses.</summary>
    public IConnection BrokerConnection => _brokerConnection ?? throw new InvalidOperationException("The factory is not initialized.");

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _rabbitMq.StartAsync());

        // Start the app (and run migrations) once, before any test runs. Test classes run in
        // parallel, and WebApplicationFactory is not thread-safe when it builds the host lazily
        // on the first CreateClient call.
        using var _ = CreateClient();

        _brokerConnection = await new ConnectionFactory { Uri = new Uri(_rabbitMq.GetConnectionString()) }.CreateConnectionAsync();
        await WaitForConsumerAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        if (_brokerConnection is not null)
        {
            await _brokerConnection.DisposeAsync();
        }

        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        await _rabbitMq.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:ShopFloor", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:RabbitMq", _rabbitMq.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
    }

    /// <summary>The API connects to RabbitMQ in the background, so a started app may not be listening yet.</summary>
    private async Task WaitForConsumerAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        while (true)
        {
            try
            {
                // RabbitMQ closes the channel when the queue does not exist, so every check uses a new one
                await using var channel = await BrokerConnection.CreateChannelAsync(cancellationToken: timeout.Token);
                var queue = await channel.QueueDeclarePassiveAsync(MachineEventTopology.Queue, timeout.Token);
                if (queue.ConsumerCount > 0)
                {
                    return;
                }
            }
            catch (OperationInterruptedException)
            {
            }

            await Task.Delay(100, timeout.Token);
        }
    }
}
