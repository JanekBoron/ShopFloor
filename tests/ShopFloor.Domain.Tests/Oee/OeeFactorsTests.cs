using ShopFloor.Domain.Oee;

namespace ShopFloor.Domain.Tests.Oee;

public class OeeFactorsTests
{
    [Fact]
    public void Oee_is_the_product_of_the_three_factors()
    {
        var factors = Factors(planned: 480, run: 400, ideal: 300, idealGood: 270);

        Assert.Equal(factors.Availability!.Value * factors.Performance!.Value * factors.Quality!.Value, factors.Oee!.Value, precision: 10);
    }

    [Fact]
    public void Combined_factors_weigh_machines_by_time_instead_of_averaging_percentages()
    {
        // Quality: 100% on a machine that made a lot, 0% on one that made very little
        var busy = Factors(planned: 100, run: 100, ideal: 90, idealGood: 90);
        var idle = Factors(planned: 100, run: 50, ideal: 10, idealGood: 0);

        var line = OeeFactors.Combine([busy, idle]);

        Assert.Equal(0.75, line.Availability);
        Assert.Equal(0.9, line.Quality);
        Assert.Equal(0.45, line.Oee);
    }

    [Fact]
    public void Nothing_to_combine_gives_no_factors()
    {
        var factors = OeeFactors.Combine([]);

        Assert.Null(factors.Availability);
        Assert.Null(factors.Oee);
    }

    private static OeeFactors Factors(int planned, int run, int ideal, int idealGood) => new(
        TimeSpan.FromMinutes(planned),
        TimeSpan.FromMinutes(run),
        TimeSpan.FromMinutes(ideal),
        TimeSpan.FromMinutes(idealGood));
}
