namespace ShopFloor.Contracts;

/// <summary>Names of the RabbitMQ exchanges and queues that machine events travel through.</summary>
public static class MachineEventTopology
{
    /// <summary>Topic exchange that machines publish to.</summary>
    public const string Exchange = "shopfloor.machine-events";

    /// <summary>Queue the API reads from.</summary>
    public const string Queue = "shopfloor.api.machine-events";

    /// <summary>Matches the routing key of every machine event.</summary>
    public const string AllEvents = "machine.#";

    public const string DeadLetterExchange = "shopfloor.machine-events.dead-letter";

    /// <summary>Messages the API could not accept, kept for inspection.</summary>
    public const string DeadLetterQueue = "shopfloor.api.machine-events.dead-letter";

    /// <summary>For example "machine.partproduced", so a consumer can subscribe to some kinds only.</summary>
    public static string RoutingKey(MachineEventKind kind) => $"machine.{kind.ToString().ToLowerInvariant()}";
}
