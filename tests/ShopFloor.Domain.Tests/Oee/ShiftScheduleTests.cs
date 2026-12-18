using ShopFloor.Domain.Oee;

namespace ShopFloor.Domain.Tests.Oee;

public class ShiftScheduleTests
{
    private readonly ShiftSchedule _schedule = new(TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"));

    [Theory]
    [InlineData("2026-01-15", Shift.Morning, "2026-01-15T05:00Z", "2026-01-15T13:00Z")]
    [InlineData("2026-01-15", Shift.Afternoon, "2026-01-15T13:00Z", "2026-01-15T21:00Z")]
    [InlineData("2026-01-15", Shift.Night, "2026-01-15T21:00Z", "2026-01-16T05:00Z")]
    [InlineData("2026-07-15", Shift.Morning, "2026-07-15T04:00Z", "2026-07-15T12:00Z")]
    public void Shift_follows_the_plants_local_time(string date, Shift shift, string from, string to)
    {
        var period = _schedule.GetPeriod(DateOnly.Parse(date), shift);

        Assert.Equal(new Period(DateTimeOffset.Parse(from), DateTimeOffset.Parse(to)), period);
    }

    [Theory]
    [InlineData("2026-03-28", 7)]
    [InlineData("2026-10-24", 9)]
    public void Night_shift_gets_shorter_or_longer_when_the_clocks_change(string date, int hours)
    {
        Assert.Equal(TimeSpan.FromHours(hours), _schedule.GetPeriod(DateOnly.Parse(date), Shift.Night).Duration);
    }
}
