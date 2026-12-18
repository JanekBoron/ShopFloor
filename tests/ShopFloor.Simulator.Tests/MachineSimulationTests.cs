using ShopFloor.Contracts;

namespace ShopFloor.Simulator.Tests;

public class MachineSimulationTests
{
    private static readonly TimeSpan IdealCycle = TimeSpan.FromSeconds(2);

    [Fact]
    public void Cycles_are_never_faster_than_ideal_or_slower_than_the_limit()
    {
        var simulation = Create(new SimulationOptions { DowntimeProbability = 0, MaxCycleSlowdown = 0.5 });

        var steps = Run(simulation, 1000);

        Assert.All(steps, s => Assert.InRange(s.Duration, IdealCycle, IdealCycle * 1.5));
    }

    [Theory]
    [InlineData(0, MachineEventKind.PartProduced)]
    [InlineData(1, MachineEventKind.PartScrapped)]
    public void Scrap_probability_decides_the_kind_of_part(double probability, MachineEventKind expected)
    {
        var simulation = Create(new SimulationOptions { DowntimeProbability = 0, ScrapProbability = probability });

        Assert.All(Run(simulation, 100), s => Assert.Equal(expected, s.Kind));
    }

    [Fact]
    public void Started_downtime_always_ends_before_anything_else_happens()
    {
        var options = new SimulationOptions { DowntimeProbability = 0.3 };
        var steps = Run(Create(options), 1001);

        var downtimes = 0;
        for (var i = 0; i < steps.Count - 1; i++)
        {
            if (steps[i].Kind == MachineEventKind.DowntimeStarted)
            {
                downtimes++;
                Assert.Equal(MachineEventKind.DowntimeEnded, steps[i + 1].Kind);
                Assert.InRange(steps[i + 1].Duration, options.MinDowntime, options.MaxDowntime);
            }
            else
            {
                Assert.NotEqual(MachineEventKind.DowntimeEnded, steps[i + 1].Kind);
            }
        }

        Assert.NotEqual(0, downtimes);
    }

    // A fixed seed makes the random sequence, and so the test, the same on every run
    private static MachineSimulation Create(SimulationOptions options) => new(IdealCycle, options, new Random(42));

    private static List<SimulationStep> Run(MachineSimulation simulation, int count) =>
        Enumerable.Range(0, count).Select(_ => simulation.Next()).ToList();
}
