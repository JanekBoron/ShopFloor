using System.Text;
using System.Text.Json;
using ShopFloor.Contracts;

namespace ShopFloor.Simulator.Tests;

public class MachineEventSerializerTests
{
    private const string Id = "01a213dc-fe63-76bd-8395-8192823b7bbb";

    [Fact]
    public void Message_survives_a_round_trip()
    {
        var message = new MachineEventMessage(Guid.NewGuid(), Guid.NewGuid(), MachineEventKind.PartScrapped, DateTimeOffset.UtcNow);

        Assert.Equal(message, MachineEventSerializer.Deserialize(MachineEventSerializer.Serialize(message)));
    }

    // Other systems may depend on this format, so changing it has to be a decision, not an accident
    [Fact]
    public void Wire_format_is_stable()
    {
        var message = new MachineEventMessage(Guid.Parse(Id), Guid.Parse(Id), MachineEventKind.DowntimeStarted, new DateTimeOffset(2026, 12, 18, 6, 0, 0, TimeSpan.Zero));

        Assert.Equal(
            $$"""{"eventId":"{{Id}}","machineId":"{{Id}}","kind":"DowntimeStarted","occurredAt":"2026-12-18T06:00:00+00:00"}""",
            Encoding.UTF8.GetString(MachineEventSerializer.Serialize(message)));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData($$"""{"eventId":"{{Id}}","machineId":"{{Id}}","occurredAt":"2026-12-18T06:00:00+00:00"}""")]
    [InlineData($$"""{"eventId":"{{Id}}","machineId":"{{Id}}","kind":"Exploded","occurredAt":"2026-12-18T06:00:00+00:00"}""")]
    public void Invalid_body_is_rejected(string body)
    {
        Assert.Throws<JsonException>(() => MachineEventSerializer.Deserialize(Encoding.UTF8.GetBytes(body)));
    }
}
