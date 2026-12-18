using ShopFloor.Domain.MachineEvents;

namespace ShopFloor.Domain.Tests.MachineEvents;

public class MachineEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_keeps_the_senders_id_and_converts_time_to_utc()
    {
        var id = Guid.NewGuid();
        var warsawTime = new DateTimeOffset(2026, 12, 18, 6, 59, 0, TimeSpan.FromHours(1));

        var machineEvent = MachineEvent.Record(id, Guid.NewGuid(), MachineEventType.PartProduced, warsawTime, Now);

        Assert.Equal(id, machineEvent.Id);
        Assert.Equal(TimeSpan.Zero, machineEvent.OccurredAt.Offset);
        Assert.Equal(Now.AddMinutes(-1), machineEvent.OccurredAt);
        Assert.Equal(Now, machineEvent.ReceivedAt);
    }

    [Fact]
    public void Record_requires_ids_and_time()
    {
        Assert.Throws<ArgumentException>(() => MachineEvent.Record(Guid.Empty, Guid.NewGuid(), MachineEventType.PartProduced, Now, Now));
        Assert.Throws<ArgumentException>(() => MachineEvent.Record(Guid.NewGuid(), Guid.Empty, MachineEventType.PartProduced, Now, Now));
        Assert.Throws<ArgumentException>(() => MachineEvent.Record(Guid.NewGuid(), Guid.NewGuid(), MachineEventType.PartProduced, default, Now));
    }
}
