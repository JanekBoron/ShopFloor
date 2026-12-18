namespace ShopFloor.Contracts;

/// <summary>
/// Something that happened on a machine, as sent over the message broker.
/// </summary>
/// <param name="EventId">Assigned by the sender and kept when the message is sent again, so receivers can spot duplicates.</param>
/// <param name="OccurredAt">When it happened on the machine, not when the message was sent.</param>
public sealed record MachineEventMessage(
    Guid EventId,
    Guid MachineId,
    MachineEventKind Kind,
    DateTimeOffset OccurredAt);
