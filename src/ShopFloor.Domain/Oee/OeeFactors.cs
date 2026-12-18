namespace ShopFloor.Domain.Oee;

/// <summary>
/// OEE and the three factors it is made of, all derived from four amounts of time.
/// A factor is null when there is nothing to measure it on, for example Quality without any parts.
/// </summary>
/// <param name="PlannedTime">Time in which the machine was supposed to produce.</param>
/// <param name="RunTime">Planned time minus downtime.</param>
/// <param name="IdealTime">Time all the parts would take at the ideal speed.</param>
/// <param name="IdealGoodTime">The same for good parts only.</param>
public sealed record OeeFactors(TimeSpan PlannedTime, TimeSpan RunTime, TimeSpan IdealTime, TimeSpan IdealGoodTime)
{
    public double? Availability => Ratio(RunTime, PlannedTime);

    /// <summary>Above 1 means the machine beats its ideal cycle time, so that time is set too high.</summary>
    public double? Performance => Ratio(IdealTime, RunTime);

    public double? Quality => Ratio(IdealGoodTime, IdealTime);

    /// <summary>
    /// Equal to Availability × Performance × Quality, where the run time and the ideal time cancel out.
    /// Computed this way it is also defined, as 0, for a machine that was down the whole time.
    /// </summary>
    public double? Oee => Ratio(IdealGoodTime, PlannedTime);

    /// <summary>
    /// Factors of several machines together. Adding up times gives every machine the weight it
    /// deserves, which an average of percentages would not.
    /// </summary>
    public static OeeFactors Combine(IEnumerable<OeeFactors> machines) =>
        machines.Aggregate(
            new OeeFactors(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero),
            (sum, machine) => new OeeFactors(
                sum.PlannedTime + machine.PlannedTime,
                sum.RunTime + machine.RunTime,
                sum.IdealTime + machine.IdealTime,
                sum.IdealGoodTime + machine.IdealGoodTime));

    private static double? Ratio(TimeSpan part, TimeSpan whole) =>
        whole == TimeSpan.Zero ? null : part / whole;
}
