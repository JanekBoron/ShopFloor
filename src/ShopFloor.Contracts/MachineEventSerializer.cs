using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShopFloor.Contracts;

/// <summary>The wire format of machine events. Sender and receiver both use it, so they cannot drift apart.</summary>
public static class MachineEventSerializer
{
    public const string ContentType = "application/json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },

        // A message without one of the fields is an error, not an event with an empty id
        RespectRequiredConstructorParameters = true,
    };

    public static byte[] Serialize(MachineEventMessage message) =>
        JsonSerializer.SerializeToUtf8Bytes(message, Options);

    /// <exception cref="JsonException">The body is not a valid machine event.</exception>
    public static MachineEventMessage Deserialize(ReadOnlySpan<byte> body) =>
        JsonSerializer.Deserialize<MachineEventMessage>(body, Options)
        ?? throw new JsonException("The message body is null.");
}
