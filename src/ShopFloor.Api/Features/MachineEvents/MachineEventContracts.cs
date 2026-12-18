using ShopFloor.Domain.MachineEvents;

namespace ShopFloor.Api.Features.MachineEvents;

public sealed record MachineEventResponse(
    Guid Id,
    Guid MachineId,
    MachineEventType Type,
    DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt)
{
    public static MachineEventResponse From(MachineEvent machineEvent) => new(
        machineEvent.Id,
        machineEvent.MachineId,
        machineEvent.Type,
        machineEvent.OccurredAt,
        machineEvent.ReceivedAt);
}
