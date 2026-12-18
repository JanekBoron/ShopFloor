namespace ShopFloor.Simulator;

public sealed class SimulationOptions
{
    /// <summary>Chance that a cycle ends with a defective part, 0 to 1.</summary>
    public double ScrapProbability { get; set; } = 0.03;

    /// <summary>Chance that the machine stops before a cycle, 0 to 1.</summary>
    public double DowntimeProbability { get; set; } = 0.01;

    /// <summary>How much longer than ideal a cycle can take: 0.25 means up to 25% longer.</summary>
    public double MaxCycleSlowdown { get; set; } = 0.25;

    public TimeSpan MinDowntime { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan MaxDowntime { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How often to ask the API for new machines.</summary>
    public TimeSpan MachineRefreshInterval { get; set; } = TimeSpan.FromSeconds(30);
}
