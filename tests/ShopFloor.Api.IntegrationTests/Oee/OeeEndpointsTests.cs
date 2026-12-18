using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using ShopFloor.Api.Data;
using ShopFloor.Api.Features.Machines;
using ShopFloor.Api.Features.Oee;
using ShopFloor.Domain.MachineEvents;
using static ShopFloor.Api.IntegrationTests.TestApi;
using static ShopFloor.Domain.MachineEvents.MachineEventType;

namespace ShopFloor.Api.IntegrationTests.Oee;

public class OeeEndpointsTests(ShopFloorApiFactory factory)
{
    // The morning shift of 15 January 2026 in Warsaw, 06:00 to 14:00 local time
    private static readonly DateTimeOffset ShiftStart = new(2026, 1, 15, 5, 0, 0, TimeSpan.Zero);
    private const string ShiftPath = "oee/shifts/2026-01-15/Morning";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Shift_oee_combines_the_machines_of_the_line()
    {
        var line = await _client.CreateLineAsync();

        // Down for the first 2 of 8 hours, then 300 good and 20 defective parts in 6 hours
        var first = await CreateMachineAsync(line.Id, "A", idealCycleTimeSeconds: 60);
        await StoreEventsAsync(
            first,
            [(DowntimeStarted, -30), (DowntimeEnded, 120), .. Parts(PartProduced, 300, from: 121), .. Parts(PartScrapped, 20, from: 440)]);

        // Never stopped, 480 good parts
        var second = await CreateMachineAsync(line.Id, "B", idealCycleTimeSeconds: 30);
        await StoreEventsAsync(second, [.. Parts(PartProduced, 480, from: 0)]);

        var result = await GetAsync(line.Id, ShiftPath);

        Assert.Equal(ShiftStart, result.From);
        Assert.Equal(ShiftStart.AddHours(8), result.To);
        Assert.Equal(
            [
                new MachineOeeResponse(first, "A", 0.75, 0.8889, 0.9375, 0.625, 21600, 7200, 300, 20),
                new MachineOeeResponse(second, "B", 1, 0.5, 1, 0.5, 28800, 0, 480, 0),
            ],
            result.Machines);
        Assert.Equal(0.875, result.Availability);
        Assert.Equal(0.6667, result.Performance);
        Assert.Equal(0.9643, result.Quality);
        Assert.Equal(0.5625, result.Oee);
    }

    [Fact]
    public async Task Only_events_inside_the_period_count()
    {
        var line = await _client.CreateLineAsync();
        var machine = await CreateMachineAsync(line.Id, "A", idealCycleTimeSeconds: 60);
        await StoreEventsAsync(machine, [(PartProduced, -1), (PartProduced, 0), (PartScrapped, 479), (PartProduced, 480)]);

        var result = Assert.Single((await GetAsync(line.Id, ShiftPath)).Machines);

        Assert.Equal(1, result.GoodParts);
        Assert.Equal(1, result.ScrappedParts);
    }

    [Fact]
    public async Task Custom_period_accepts_any_utc_offset()
    {
        var line = await _client.CreateLineAsync();
        var machine = await CreateMachineAsync(line.Id, "A", idealCycleTimeSeconds: 60);
        await StoreEventsAsync(machine, [.. Parts(PartProduced, 30, from: 0)]);

        // The plus sign has to be encoded, in a query string it means a space
        var result = await GetAsync(line.Id, "oee?from=2026-01-15T06:00:00%2B01:00&to=2026-01-15T06:00:00Z");

        Assert.Equal(ShiftStart, result.From);
        Assert.Equal(0.5, result.Oee);
    }

    [Fact]
    public async Task Period_in_progress_is_calculated_up_to_now()
    {
        var line = await _client.CreateLineAsync();
        var before = DateTimeOffset.UtcNow;

        var result = await GetAsync(line.Id, $"oee?from={before.AddHours(-1):yyyy-MM-ddTHH:mm:ssZ}&to={before.AddHours(1):yyyy-MM-ddTHH:mm:ssZ}");

        Assert.InRange(result.To, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Line_without_machines_has_no_oee()
    {
        var line = await _client.CreateLineAsync();

        var result = await GetAsync(line.Id, ShiftPath);

        Assert.Null(result.Oee);
        Assert.Empty(result.Machines);
    }

    [Theory]
    [InlineData("oee?from=2026-01-15T06:00:00Z&to=2026-01-15T06:00:00Z", "to")]
    [InlineData("oee?from=2026-01-01T00:00:00Z&to=2026-01-08T00:00:01Z", "to")]
    [InlineData("oee?from=2100-01-01T00:00:00Z&to=2100-01-02T00:00:00Z", "from")]
    [InlineData("oee/shifts/2100-01-01/Morning", "date")]
    [InlineData("oee/shifts/2026-01-15/7", "shift")]
    public async Task Invalid_period_returns_validation_problem(string path, string parameter)
    {
        var line = await _client.CreateLineAsync();

        var response = await _client.GetAsync($"/api/lines/{line.Id}/{path}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([parameter], (await response.ReadAsync<ValidationProblemDetails>()).Errors.Keys);
    }

    [Fact]
    public async Task Unknown_line_returns_not_found()
    {
        var response = await _client.GetAsync($"/api/lines/{Guid.NewGuid()}/{ShiftPath}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static IEnumerable<(MachineEventType, int)> Parts(MachineEventType type, int count, int from) =>
        // Their spacing does not matter for OEE, only that they are in order and within the shift
        Enumerable.Range(0, count).Select(i => (type, Math.Min(from + i, 479)));

    private async Task<LineOeeResponse> GetAsync(Guid lineId, string path) =>
        (await _client.GetFromJsonAsync<LineOeeResponse>($"/api/lines/{lineId}/{path}", Json, Ct))!;

    private async Task<Guid> CreateMachineAsync(Guid lineId, string code, double idealCycleTimeSeconds)
    {
        var response = await _client.PostAsJsonAsync($"/api/lines/{lineId}/machines", new CreateMachineRequest(code, "Machine", idealCycleTimeSeconds), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<MachineResponse>()).Id;
    }

    /// <summary>Writes straight to the database. The way through RabbitMQ has its own tests.</summary>
    private async Task StoreEventsAsync(Guid machineId, (MachineEventType Type, int Minute)[] events)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopFloorDbContext>();

        db.MachineEvents.AddRange(events.Select(e =>
            MachineEvent.Record(Guid.CreateVersion7(), machineId, e.Type, ShiftStart.AddMinutes(e.Minute), DateTimeOffset.UtcNow)));
        await db.SaveChangesAsync(Ct);
    }
}
