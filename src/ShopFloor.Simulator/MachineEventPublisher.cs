using RabbitMQ.Client;
using ShopFloor.Contracts;

namespace ShopFloor.Simulator;

/// <summary>Sends machine events to RabbitMQ over one connection shared by all machines.</summary>
public sealed class MachineEventPublisher(IConfiguration configuration, ILogger<MachineEventPublisher> logger) : IAsyncDisposable
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    // With confirmations on, publishing completes only when RabbitMQ has taken over the message
    private static readonly CreateChannelOptions ChannelOptions = new(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true);

    // A channel must not be used by several publishers at the same time
    private readonly SemaphoreSlim _lock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Sends the event and tries again until RabbitMQ confirms it. The event keeps its id,
    /// so the receiver can drop the copy if an earlier attempt did get through.
    /// </summary>
    public async Task PublishAsync(MachineEventMessage message, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                await PublishOnceAsync(message, ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not publish event {EventId}, trying again in {Delay}", message.EventId, RetryDelay);
                await Task.Delay(RetryDelay, ct);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _lock.Dispose();
    }

    private async Task PublishOnceAsync(MachineEventMessage message, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var channel = await GetChannelAsync(ct);

            var properties = new BasicProperties
            {
                MessageId = message.EventId.ToString(),
                ContentType = MachineEventSerializer.ContentType,

                // Survives a restart of RabbitMQ
                DeliveryMode = DeliveryModes.Persistent,
            };

            // mandatory: fail when no queue would receive the message, instead of losing it silently
            await channel.BasicPublishAsync(
                MachineEventTopology.Exchange,
                MachineEventTopology.RoutingKey(message.Kind),
                mandatory: true,
                properties,
                MachineEventSerializer.Serialize(message),
                ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await DisconnectAsync();

        var factory = new ConnectionFactory
        {
            Uri = new Uri(configuration.GetConnectionString("RabbitMq")
                ?? throw new InvalidOperationException("Connection string 'RabbitMq' is missing.")),
            ClientProvidedName = "shopfloor-simulator",

            // Publishing again opens a new connection when needed
            AutomaticRecoveryEnabled = false,
        };

        _connection = await factory.CreateConnectionAsync(ct);
        _channel = await _connection.CreateChannelAsync(ChannelOptions, ct);
        await _channel.ExchangeDeclareAsync(MachineEventTopology.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        logger.LogInformation("Connected to RabbitMQ");
        return _channel;
    }

    private async Task DisconnectAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }
}
