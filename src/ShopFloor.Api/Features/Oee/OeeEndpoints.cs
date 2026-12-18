using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ShopFloor.Api.Data;
using ShopFloor.Domain.MachineEvents;
using ShopFloor.Domain.Machines;
using ShopFloor.Domain.Oee;

namespace ShopFloor.Api.Features.Oee;

public static class OeeEndpoints
{
    // Every event in the period is read, so its length decides how much work a request can cause
    private static readonly TimeSpan MaxPeriod = TimeSpan.FromDays(7);

    public static IEndpointRouteBuilder MapOeeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/lines/{lineId:guid}/oee").WithTags("OEE");

        group.MapGet("/", GetLineOee).WithName("GetLineOee");
        group.MapGet("/shifts/{date}/{shift}", GetLineShiftOee).WithName("GetLineShiftOee");

        return app;
    }

    private static async Task<Results<Ok<LineOeeResponse>, NotFound, ValidationProblem>> GetLineOee(
        Guid lineId,
        DateTimeOffset from,
        DateTimeOffset to,
        ShopFloorDbContext db,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        if (to <= from)
        {
            return Invalid(nameof(to), "Must be later than 'from'.");
        }

        if (to - from > MaxPeriod)
        {
            return Invalid(nameof(to), $"The period cannot be longer than {MaxPeriod.TotalDays} days.");
        }

        if (new Period(from, to).ElapsedAt(timeProvider.GetUtcNow()) is not { } period)
        {
            return Invalid(nameof(from), "The period has not started yet.");
        }

        return await CalculateAsync(lineId, period, db, ct);
    }

    private static async Task<Results<Ok<LineOeeResponse>, NotFound, ValidationProblem>> GetLineShiftOee(
        Guid lineId,
        DateOnly date,
        Shift shift,
        ShiftSchedule schedule,
        ShopFloorDbContext db,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        if (!Enum.IsDefined(shift))
        {
            return Invalid(nameof(shift), $"Must be one of: {string.Join(", ", Enum.GetNames<Shift>())}.");
        }

        if (schedule.GetPeriod(date, shift).ElapsedAt(timeProvider.GetUtcNow()) is not { } period)
        {
            return Invalid(nameof(date), "The shift has not started yet.");
        }

        return await CalculateAsync(lineId, period, db, ct);
    }

    private static async Task<Results<Ok<LineOeeResponse>, NotFound, ValidationProblem>> CalculateAsync(
        Guid lineId,
        Period period,
        ShopFloorDbContext db,
        CancellationToken ct)
    {
        if (!await db.ProductionLines.AnyAsync(l => l.Id == lineId, ct))
        {
            return TypedResults.NotFound();
        }

        var machines = await db.Machines
            .AsNoTracking()
            .Where(m => m.LineId == lineId)
            .OrderBy(m => m.Code)
            .ToListAsync(ct);

        var results = new List<(Machine, MachineOee)>();
        foreach (var machine in machines)
        {
            results.Add((machine, await CalculateAsync(machine, period, db, ct)));
        }

        return TypedResults.Ok(LineOeeResponse.Create(lineId, period, results));
    }

    private static async Task<MachineOee> CalculateAsync(Machine machine, Period period, ShopFloorDbContext db, CancellationToken ct)
    {
        var events = db.MachineEvents.Where(e => e.MachineId == machine.Id);

        var lastEventBefore = await events
            .Where(e => e.OccurredAt < period.From)
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Select(e => (MachineEventType?)e.Type)
            .FirstOrDefaultAsync(ct);

        var calculation = new MachineOeeCalculation(period, machine.IdealCycleTime, lastEventBefore);

        // Read row by row instead of loading all events into a list first
        var eventsInPeriod = events
            .Where(e => e.OccurredAt >= period.From && e.OccurredAt < period.To)
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Select(e => new { e.Type, e.OccurredAt })
            .AsAsyncEnumerable();

        await foreach (var machineEvent in eventsInPeriod.WithCancellation(ct))
        {
            calculation.Add(machineEvent.Type, machineEvent.OccurredAt);
        }

        return calculation.GetResult();
    }

    private static ValidationProblem Invalid(string parameter, string error) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [parameter] = [error] });
}
