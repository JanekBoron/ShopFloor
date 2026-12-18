namespace ShopFloor.Domain.Oee;

/// <summary>Translates shifts, which follow the clock on the plant's wall, into periods in UTC.</summary>
public sealed class ShiftSchedule(TimeZoneInfo plantTimeZone)
{
    /// <summary>Usually 8 hours, but a night shift has 7 or 9 when the clocks change.</summary>
    public Period GetPeriod(DateOnly date, Shift shift)
    {
        var (start, end) = shift switch
        {
            Shift.Morning => (At(date, 6), At(date, 14)),
            Shift.Afternoon => (At(date, 14), At(date, 22)),
            Shift.Night => (At(date, 22), At(date.AddDays(1), 6)),
            _ => throw new ArgumentOutOfRangeException(nameof(shift), shift, "Unknown shift."),
        };

        return new Period(start, end);
    }

    private DateTimeOffset At(DateOnly date, int hour)
    {
        var plantTime = date.ToDateTime(new TimeOnly(hour, 0));
        return new DateTimeOffset(plantTime, plantTimeZone.GetUtcOffset(plantTime));
    }
}
