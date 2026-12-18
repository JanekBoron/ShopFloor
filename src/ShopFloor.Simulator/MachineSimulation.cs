using ShopFloor.Contracts;

namespace ShopFloor.Simulator;

/// <summary>What the machine does next: wait for <paramref name="Duration"/>, then report <paramref name="Kind"/>.</summary>
public readonly record struct SimulationStep(TimeSpan Duration, MachineEventKind Kind);

/// <summary>
/// Decides how one machine behaves. It only returns steps and never waits or sends anything,
/// so tests can run through thousands of cycles at once.
/// </summary>
public sealed class MachineSimulation(TimeSpan idealCycleTime, SimulationOptions options, Random random)
{
    private bool _isDown;

    public SimulationStep Next()
    {
        if (_isDown)
        {
            _isDown = false;
            var downtime = options.MinDowntime + (options.MaxDowntime - options.MinDowntime) * random.NextDouble();
            return new SimulationStep(downtime, MachineEventKind.DowntimeEnded);
        }

        if (random.NextDouble() < options.DowntimeProbability)
        {
            _isDown = true;
            return new SimulationStep(TimeSpan.Zero, MachineEventKind.DowntimeStarted);
        }

        var cycleTime = idealCycleTime * (1 + options.MaxCycleSlowdown * random.NextDouble());
        var kind = random.NextDouble() < options.ScrapProbability
            ? MachineEventKind.PartScrapped
            : MachineEventKind.PartProduced;

        return new SimulationStep(cycleTime, kind);
    }
}
