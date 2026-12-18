using System.Net.Http.Json;

namespace ShopFloor.Simulator;

/// <summary>The part of the API's machine response that the simulator needs.</summary>
public sealed record SimulatedMachine(Guid Id, string Code, double IdealCycleTimeSeconds);

public sealed class ShopFloorApiClient(HttpClient httpClient)
{
    public async Task<IReadOnlyList<SimulatedMachine>> GetMachinesAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<List<SimulatedMachine>>("/api/machines", ct) ?? [];
}
