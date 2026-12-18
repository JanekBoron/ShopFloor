using System.Net.Sockets;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using ShopFloor.Contracts;

namespace ShopFloor.Api.Features.MachineEvents;

/// <summary>
/// Reads machine events from RabbitMQ for as long as the API runs and hands them to
/// <see cref="MachineEventRecorder"/>. A message is acknowledged only after it is stored,
/// so an event is not lost when the API stops halfway.
/// </summary>
public sealed class MachineEventConsumer(
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    ILogger<MachineEventConsumer> logger) : BackgroundService
{
    // How many unacknowledged messages RabbitMQ may send ahead
    private const ushort PrefetchCount = 50;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString("RabbitMq")
            ?? throw new InvalidOperationException("Connection string 'RabbitMq' is missing.");

        var factory = new ConnectionFactory
        {
            Uri = new Uri(connectionString),
            ClientProvidedName = "shopfloor-api",

            // The loop below reconnects. Unlike the built-in recovery, it also covers the first
            // connection and a channel that closes on its own.
            AutomaticRecoveryEnabled = false,
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeUntilDisconnectedAsync(factory, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Not connected to RabbitMQ, trying again in {Delay}", RetryDelay);
            }

            await Task.Delay(RetryDelay, stoppingToken);
        }
    }

    private async Task ConsumeUntilDisconnectedAsync(ConnectionFactory factory, CancellationToken stoppingToken)
    {
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        var disconnected = new TaskCompletionSource<ShutdownEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, reason) =>
        {
            disconnected.TrySetResult(reason);
            return Task.CompletedTask;
        };

        await DeclareTopologyAsync(channel, stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, PrefetchCount, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, stoppingToken);
        await channel.BasicConsumeAsync(MachineEventTopology.Queue, autoAck: false, consumer, stoppingToken);

        logger.LogInformation("Consuming machine events from {Queue}", MachineEventTopology.Queue);

        var reason = await disconnected.Task.WaitAsync(stoppingToken);
        logger.LogWarning("Connection to RabbitMQ closed: {Reason}", reason.ReplyText);
    }

    /// <summary>Creates the exchanges and queues, or confirms that they exist with the same settings.</summary>
    private static async Task DeclareTopologyAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(MachineEventTopology.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(MachineEventTopology.DeadLetterExchange, ExchangeType.Fanout, durable: true, cancellationToken: ct);

        await channel.QueueDeclareAsync(
            MachineEventTopology.DeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: ct);
        await channel.QueueBindAsync(MachineEventTopology.DeadLetterQueue, MachineEventTopology.DeadLetterExchange, routingKey: "", cancellationToken: ct);

        await channel.QueueDeclareAsync(
            MachineEventTopology.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = MachineEventTopology.DeadLetterExchange,
            },
            cancellationToken: ct);
        await channel.QueueBindAsync(MachineEventTopology.Queue, MachineEventTopology.Exchange, MachineEventTopology.AllEvents, cancellationToken: ct);
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        // Stops waiting for the database when the API stops or the channel closes.
        // The message was not acknowledged, so RabbitMQ delivers it again.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, delivery.CancellationToken);
        var ct = cts.Token;

        try
        {
            // The body is only valid until the first await, so it is read before anything else
            var message = MachineEventSerializer.Deserialize(delivery.Body.Span);

            if (await RecordAsync(message, ct) == RecordResult.UnknownMachine)
            {
                logger.LogWarning("Machine event {EventId} is for unknown machine {MachineId}, moving it to the dead-letter queue", message.EventId, message.MachineId);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, ct);
                return;
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // Stopping or disconnected, the message will be delivered again
        }
        catch (Exception ex) when (ex is not OperationInterruptedException)
        {
            // An invalid message or a bug: delivering it again would fail the same way,
            // and leaving it unacknowledged would slowly block the queue
            logger.LogError(ex, "Cannot handle machine event, moving it to the dead-letter queue");
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, ct);
        }
    }

    /// <summary>
    /// Stores the event, waiting as long as the database is unavailable. Meanwhile no further
    /// messages are handled; they stay safe in the queue.
    /// </summary>
    private async Task<RecordResult> RecordAsync(MachineEventMessage message, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                // DbContext lives for one unit of work, here one message
                await using var scope = scopeFactory.CreateAsyncScope();
                var recorder = scope.ServiceProvider.GetRequiredService<MachineEventRecorder>();
                return await recorder.RecordAsync(message, ct);
            }
            catch (Exception ex) when (IsDatabaseUnavailable(ex))
            {
                logger.LogWarning(ex, "Database unavailable, trying to store machine event {EventId} again in {Delay}", message.EventId, RetryDelay);
                await Task.Delay(RetryDelay, ct);
            }
        }
    }

    // EF Core wraps the original error, so the whole chain has to be checked
    private static bool IsDatabaseUnavailable(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is NpgsqlException { IsTransient: true } or SocketException)
            {
                return true;
            }
        }

        return false;
    }
}
