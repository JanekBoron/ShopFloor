namespace ShopFloor.Domain.MachineEvents;

/// <summary>
/// A fact reported by a machine. Events are only ever added, never changed,
/// and OEE is calculated from them.
/// </summary>
public sealed class MachineEvent
{
    // Used by EF Core
    private MachineEvent()
    {
    }

    /// <summary>Assigned by the sender, so the same event received twice has the same id.</summary>
    public Guid Id { get; private set; }

    public Guid MachineId { get; private set; }

    public MachineEventType Type { get; private set; }

    /// <summary>When it happened on the machine. This is the time that counts for OEE.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>When ShopFloor stored it. Later than <see cref="OccurredAt"/> if the message waited in the queue.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    public static MachineEvent Record(
        Guid id,
        Guid machineId,
        MachineEventType type,
        DateTimeOffset occurredAt,
        DateTimeOffset receivedAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Event id is required.", nameof(id));
        }

        if (machineId == Guid.Empty)
        {
            throw new ArgumentException("Machine id is required.", nameof(machineId));
        }

        if (occurredAt == default)
        {
            throw new ArgumentException("Time of the event is required.", nameof(occurredAt));
        }

        return new MachineEvent
        {
            Id = id,
            MachineId = machineId,
            Type = type,
            OccurredAt = occurredAt.ToUniversalTime(),
            ReceivedAt = receivedAt.ToUniversalTime(),
        };
    }
}
