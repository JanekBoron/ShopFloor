using ShopFloor.Domain.MachineEvents;
using ShopFloor.Domain.Oee;
using static ShopFloor.Domain.MachineEvents.MachineEventType;

namespace ShopFloor.Domain.Tests.Oee;

public class MachineOeeCalculationTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 15, 5, 0, 0, TimeSpan.Zero);
    private static readonly Period Shift = new(Start, Start.AddHours(8));
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    [Fact]
    public void Typical_shift()
    {
        // 8 hours with 48 minutes of downtime, then 370 good and 19 defective parts, 1 minute each
        var calculation = new MachineOeeCalculation(Shift, OneMinute, lastEventBefore: null);
        calculation.Add(DowntimeStarted, Start);
        calculation.Add(DowntimeEnded, Start.AddMinutes(48));
        for (var i = 1; i <= 389; i++)
        {
            calculation.Add(i <= 370 ? PartProduced : PartScrapped, Start.AddMinutes(48 + i));
        }

        var result = calculation.GetResult();

        Assert.Equal(370, result.GoodParts);
        Assert.Equal(19, result.ScrappedParts);
        Assert.Equal(0.900, result.Factors.Availability!.Value, precision: 3);
        Assert.Equal(0.900, result.Factors.Performance!.Value, precision: 3);
        Assert.Equal(0.951, result.Factors.Quality!.Value, precision: 3);
        Assert.Equal(0.771, result.Factors.Oee!.Value, precision: 3);
    }

    [Fact]
    public void Downtime_that_started_before_the_period_counts_from_its_start()
    {
        Assert.Equal(TimeSpan.FromHours(1), Downtime(DowntimeStarted, (DowntimeEnded, 60)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PartProduced)]
    [InlineData(DowntimeEnded)]
    public void Machine_is_running_at_the_start_unless_its_last_event_was_a_downtime(MachineEventType? lastEventBefore)
    {
        Assert.Equal(TimeSpan.Zero, Downtime(lastEventBefore));
    }

    [Fact]
    public void Downtime_that_never_ended_counts_to_the_end_of_the_period()
    {
        Assert.Equal(TimeSpan.FromHours(2), Downtime(null, (DowntimeStarted, 360)));
    }

    [Fact]
    public void Machine_down_for_the_whole_period_has_zero_oee()
    {
        var factors = Calculate(DowntimeStarted).Factors;

        Assert.Equal(0, factors.Availability);
        Assert.Null(factors.Performance);
        Assert.Null(factors.Quality);
        Assert.Equal(0, factors.Oee);
    }

    [Theory]
    [InlineData(PartProduced)]
    [InlineData(PartScrapped)]
    public void Part_ends_a_downtime_whose_end_was_not_reported(MachineEventType part)
    {
        Assert.Equal(TimeSpan.FromMinutes(30), Downtime(null, (DowntimeStarted, 10), (part, 40), (part, 41)));
    }

    [Fact]
    public void Repeated_start_or_end_of_downtime_changes_nothing()
    {
        Assert.Equal(
            TimeSpan.FromMinutes(20),
            Downtime(null, (DowntimeEnded, 5), (DowntimeStarted, 10), (DowntimeStarted, 20), (DowntimeEnded, 30), (DowntimeEnded, 40)));
    }

    [Fact]
    public void Separate_downtimes_add_up()
    {
        Assert.Equal(
            TimeSpan.FromMinutes(15),
            Downtime(null, (DowntimeStarted, 10), (DowntimeEnded, 20), (DowntimeStarted, 30), (DowntimeEnded, 35)));
    }

    [Fact]
    public void Machine_without_events_has_full_availability_but_zero_oee()
    {
        var factors = Calculate(null).Factors;

        Assert.Equal(1, factors.Availability);
        Assert.Equal(0, factors.Performance);
        Assert.Null(factors.Quality);
        Assert.Equal(0, factors.Oee);
    }

    [Fact]
    public void Events_out_of_order_or_outside_the_period_are_rejected()
    {
        var calculation = new MachineOeeCalculation(Shift, OneMinute, lastEventBefore: null);
        calculation.Add(PartProduced, Start.AddMinutes(10));

        Assert.Throws<ArgumentException>(() => calculation.Add(PartProduced, Start.AddMinutes(9)));
        Assert.Throws<ArgumentException>(() => calculation.Add(PartProduced, Shift.To));
    }

    private static TimeSpan Downtime(MachineEventType? lastEventBefore, params (MachineEventType Type, int Minute)[] events)
    {
        var factors = Calculate(lastEventBefore, events).Factors;
        return factors.PlannedTime - factors.RunTime;
    }

    private static MachineOee Calculate(MachineEventType? lastEventBefore, params (MachineEventType Type, int Minute)[] events)
    {
        var calculation = new MachineOeeCalculation(Shift, OneMinute, lastEventBefore);
        foreach (var (type, minute) in events)
        {
            calculation.Add(type, Start.AddMinutes(minute));
        }

        return calculation.GetResult();
    }
}
