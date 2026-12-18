using ShopFloor.Domain.Machines;
using ShopFloor.Domain.Oee;

namespace ShopFloor.Api.Features.Oee;

/// <param name="To">End of the calculated period. Earlier than requested if the period is still going on.</param>
public sealed record LineOeeResponse(
    Guid LineId,
    DateTimeOffset From,
    DateTimeOffset To,
    double? Availability,
    double? Performance,
    double? Quality,
    double? Oee,
    IReadOnlyList<MachineOeeResponse> Machines)
{
    public static LineOeeResponse Create(Guid lineId, Period period, IReadOnlyList<(Machine Machine, MachineOee Oee)> machines)
    {
        var line = OeeFactors.Combine(machines.Select(m => m.Oee.Factors));

        return new LineOeeResponse(
            lineId,
            period.From,
            period.To,
            Rounded(line.Availability),
            Rounded(line.Performance),
            Rounded(line.Quality),
            Rounded(line.Oee),
            machines.Select(m => MachineOeeResponse.Create(m.Machine, m.Oee)).ToList());
    }

    internal static double? Rounded(double? factor) => factor is { } value ? Math.Round(value, 4) : null;
}

public sealed record MachineOeeResponse(
    Guid MachineId,
    string Code,
    double? Availability,
    double? Performance,
    double? Quality,
    double? Oee,
    double RunTimeSeconds,
    double DowntimeSeconds,
    int GoodParts,
    int ScrappedParts)
{
    public static MachineOeeResponse Create(Machine machine, MachineOee oee) => new(
        machine.Id,
        machine.Code,
        LineOeeResponse.Rounded(oee.Factors.Availability),
        LineOeeResponse.Rounded(oee.Factors.Performance),
        LineOeeResponse.Rounded(oee.Factors.Quality),
        LineOeeResponse.Rounded(oee.Factors.Oee),
        oee.Factors.RunTime.TotalSeconds,
        (oee.Factors.PlannedTime - oee.Factors.RunTime).TotalSeconds,
        oee.GoodParts,
        oee.ScrappedParts);
}
