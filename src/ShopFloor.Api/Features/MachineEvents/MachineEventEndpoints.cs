using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ShopFloor.Api.Data;

namespace ShopFloor.Api.Features.MachineEvents;

public static class MachineEventEndpoints
{
    private const int MaxLimit = 1000;

    public static IEndpointRouteBuilder MapMachineEventEndpoints(this IEndpointRouteBuilder app)
    {
        // Read only: events come in through RabbitMQ, see MachineEventConsumer
        app.MapGet("/api/machines/{machineId:guid}/events", GetMachineEvents)
            .WithTags("Machine events")
            .WithName("GetMachineEvents");

        return app;
    }

    /// <summary>The latest events of a machine, newest first.</summary>
    private static async Task<Results<Ok<List<MachineEventResponse>>, NotFound>> GetMachineEvents(
        Guid machineId,
        ShopFloorDbContext db,
        CancellationToken ct,
        [Range(1, MaxLimit)] int limit = 100)
    {
        if (!await db.Machines.AnyAsync(m => m.Id == machineId, ct))
        {
            return TypedResults.NotFound();
        }

        var events = await db.MachineEvents
            .AsNoTracking()
            .Where(e => e.MachineId == machineId)
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Take(limit)
            .ToListAsync(ct);

        return TypedResults.Ok(events.Select(MachineEventResponse.From).ToList());
    }
}
