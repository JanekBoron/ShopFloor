using Microsoft.EntityFrameworkCore;
using ShopFloor.Api.Data;
using ShopFloor.Contracts;
using ShopFloor.Domain.MachineEvents;

namespace ShopFloor.Api.Features.MachineEvents;

public enum RecordResult
{
    Recorded,

    /// <summary>The event was already stored. Nothing to do, and not an error.</summary>
    Duplicate,

    UnknownMachine,
}

/// <summary>Stores machine events. Knows nothing about RabbitMQ.</summary>
public sealed class MachineEventRecorder(ShopFloorDbContext db, TimeProvider timeProvider)
{
    public async Task<RecordResult> RecordAsync(MachineEventMessage message, CancellationToken ct)
    {
        var machineEvent = MachineEvent.Record(
            message.EventId,
            message.MachineId,
            ToDomain(message.Kind),
            message.OccurredAt,
            timeProvider.GetUtcNowForDatabase());

        if (!await db.Machines.AnyAsync(m => m.Id == message.MachineId, ct))
        {
            return RecordResult.UnknownMachine;
        }

        db.MachineEvents.Add(machineEvent);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(DatabaseConstraints.MachineEventPrimaryKey))
        {
            // RabbitMQ delivers at least once, so the same event can arrive again
            return RecordResult.Duplicate;
        }

        return RecordResult.Recorded;
    }

    // The contract and the domain have separate enums, so one can change without silently changing the other
    private static MachineEventType ToDomain(MachineEventKind kind) => kind switch
    {
        MachineEventKind.PartProduced => MachineEventType.PartProduced,
        MachineEventKind.PartScrapped => MachineEventType.PartScrapped,
        MachineEventKind.DowntimeStarted => MachineEventType.DowntimeStarted,
        MachineEventKind.DowntimeEnded => MachineEventType.DowntimeEnded,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown machine event kind."),
    };
}
