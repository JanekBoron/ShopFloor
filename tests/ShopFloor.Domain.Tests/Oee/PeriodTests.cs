using ShopFloor.Domain.Oee;

namespace ShopFloor.Domain.Tests.Oee;

public class PeriodTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 15, 5, 0, 0, TimeSpan.Zero);
    private static readonly Period Shift = new(Start, Start.AddHours(8));

    [Fact]
    public void Period_must_end_after_it_starts()
    {
        Assert.Throws<ArgumentException>(() => new Period(Start, Start));
        Assert.Throws<ArgumentException>(() => new Period(Start, Start.AddSeconds(-1)));
    }

    [Fact]
    public void Only_the_part_that_has_passed_counts()
    {
        Assert.Null(Shift.ElapsedAt(Start));
        Assert.Equal(new Period(Start, Start.AddHours(3)), Shift.ElapsedAt(Start.AddHours(3)));
        Assert.Equal(Shift, Shift.ElapsedAt(Start.AddHours(20)));
    }
}
