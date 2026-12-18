using System.Net;
using System.Net.Http.Json;
using System.Text;
using RabbitMQ.Client;
using ShopFloor.Api.Features.MachineEvents;
using ShopFloor.Api.Features.Machines;
using ShopFloor.Contracts;
using ShopFloor.Domain.MachineEvents;
using static ShopFloor.Api.IntegrationTests.TestApi;

namespace ShopFloor.Api.IntegrationTests.MachineEvents;

public class MachineEventsTests(ShopFloorApiFactory factory)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Published_events_are_stored_and_listed_newest_first()
    {
        var machineId = await CreateMachineAsync();
        MachineEventMessage[] sent =
        [
            NewEvent(machineId, MachineEventKind.PartProduced, Start),
            NewEvent(machineId, MachineEventKind.PartScrapped, Start.AddSeconds(1)),
            NewEvent(machineId, MachineEventKind.DowntimeStarted, Start.AddSeconds(2)),
            NewEvent(machineId, MachineEventKind.DowntimeEnded, Start.AddSeconds(3)),
        ];

        await PublishAsync(sent);

        var stored = await WaitForEventsAsync(machineId, count: 4);
        Assert.Equal(sent.Reverse().Select(e => e.EventId), stored.Select(e => e.Id));
        Assert.Equal(sent.Reverse().Select(e => e.OccurredAt), stored.Select(e => e.OccurredAt));
        Assert.Equal(
            [MachineEventType.DowntimeEnded, MachineEventType.DowntimeStarted, MachineEventType.PartScrapped, MachineEventType.PartProduced],
            stored.Select(e => e.Type));
    }

    [Fact]
    public async Task Event_delivered_twice_is_stored_once()
    {
        var machineId = await CreateMachineAsync();
        var repeated = NewEvent(machineId, MachineEventKind.PartProduced, Start);
        var last = NewEvent(machineId, MachineEventKind.PartProduced, Start.AddSeconds(1));

        // Messages are handled in order, so once the last one is stored, the copy was handled too
        await PublishAsync(repeated, repeated, last);

        var stored = await WaitForEventsAsync(machineId, count: 2);
        Assert.Equal([last.EventId, repeated.EventId], stored.Select(e => e.Id));
    }

    [Fact]
    public async Task Messages_that_cannot_be_stored_go_to_the_dead_letter_queue()
    {
        var machineId = await CreateMachineAsync();
        var malformed = Encoding.UTF8.GetBytes($"not an event {Guid.NewGuid()}");
        var unknownMachine = MachineEventSerializer.Serialize(NewEvent(Guid.NewGuid(), MachineEventKind.PartProduced, Start));
        var emptyId = MachineEventSerializer.Serialize(NewEvent(machineId, MachineEventKind.PartProduced, Start) with { EventId = Guid.Empty });

        await PublishRawAsync(malformed, unknownMachine, emptyId);

        Assert.Equal(
            new[] { malformed, unknownMachine, emptyId }.Select(Encoding.UTF8.GetString),
            await ReadDeadLettersAsync(count: 3));

        // Bad messages must not stop the good ones behind them
        await PublishAsync(NewEvent(machineId, MachineEventKind.PartProduced, Start));
        await WaitForEventsAsync(machineId, count: 1);
    }

    [Fact]
    public async Task Limit_returns_only_the_latest_events()
    {
        var machineId = await CreateMachineAsync();
        var older = NewEvent(machineId, MachineEventKind.PartProduced, Start);
        var newer = NewEvent(machineId, MachineEventKind.PartProduced, Start.AddSeconds(1));
        await PublishAsync(older, newer);
        await WaitForEventsAsync(machineId, count: 2);

        var latest = await _client.GetFromJsonAsync<List<MachineEventResponse>>($"/api/machines/{machineId}/events?limit=1", Json, Ct);

        Assert.Equal(newer.EventId, Assert.Single(latest!).Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    public async Task Invalid_limit_returns_validation_problem(int limit)
    {
        var response = await _client.GetAsync($"/api/machines/{Guid.NewGuid()}/events?limit={limit}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Events_of_unknown_machine_return_not_found()
    {
        var response = await _client.GetAsync($"/api/machines/{Guid.NewGuid()}/events", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static MachineEventMessage NewEvent(Guid machineId, MachineEventKind kind, DateTimeOffset occurredAt) =>
        new(Guid.CreateVersion7(), machineId, kind, occurredAt);

    private async Task<Guid> CreateMachineAsync()
    {
        var line = await _client.CreateLineAsync();
        var response = await _client.PostAsJsonAsync($"/api/lines/{line.Id}/machines", new CreateMachineRequest("M1", "Machine", 1), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<MachineResponse>()).Id;
    }

    private Task PublishAsync(params MachineEventMessage[] messages) =>
        PublishRawAsync(messages.Select(MachineEventSerializer.Serialize).ToArray());

    private async Task PublishRawAsync(params byte[][] bodies)
    {
        var options = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
        await using var channel = await factory.BrokerConnection.CreateChannelAsync(options, Ct);

        foreach (var body in bodies)
        {
            await channel.BasicPublishAsync(MachineEventTopology.Exchange, "machine.test", mandatory: true, body, Ct);
        }
    }

    /// <summary>Events are stored in the background, so the test asks until they are there.</summary>
    private async Task<List<MachineEventResponse>> WaitForEventsAsync(Guid machineId, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        while (true)
        {
            var events = await _client.GetFromJsonAsync<List<MachineEventResponse>>($"/api/machines/{machineId}/events", Json, timeout.Token);
            if (events!.Count >= count)
            {
                Assert.Equal(count, events.Count);
                return events;
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    private async Task<List<string>> ReadDeadLettersAsync(int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        await using var channel = await factory.BrokerConnection.CreateChannelAsync(cancellationToken: timeout.Token);
        var bodies = new List<string>();

        while (bodies.Count < count)
        {
            var message = await channel.BasicGetAsync(MachineEventTopology.DeadLetterQueue, autoAck: true, timeout.Token);
            if (message is null)
            {
                await Task.Delay(50, timeout.Token);
                continue;
            }

            bodies.Add(Encoding.UTF8.GetString(message.Body.Span));
        }

        return bodies;
    }
}
