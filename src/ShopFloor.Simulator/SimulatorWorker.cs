using Microsoft.Extensions.Options;
using ShopFloor.Contracts;

namespace ShopFloor.Simulator;

/// <summary>Runs every machine known to the API side by side, each in its own loop.</summary>
public sealed class SimulatorWorker(
    IServiceScopeFactory scopeFactory,
    MachineEventPublisher publisher,
    IOptions<SimulationOptions> options,
    TimeProvider timeProvider,
    ILogger<SimulatorWorker> logger) : BackgroundService
{
    private readonly Dictionary<Guid, Task> _machines = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                await StartNewMachinesAsync(stoppingToken);
                await Task.Delay(options.Value.MachineRefreshInterval, timeProvider, stoppingToken);
            }
        }
        finally
        {
            // Let the machines finish before the publisher is disposed
            await Task.WhenAll(_machines.Values).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task StartNewMachinesAsync(CancellationToken ct)
    {
        IReadOnlyList<SimulatedMachine> machines;
        try
        {
            // The HTTP client is short-lived, this worker is not, so it gets a new one each time
            await using var scope = scopeFactory.CreateAsyncScope();
            machines = await scope.ServiceProvider.GetRequiredService<ShopFloorApiClient>().GetMachinesAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Could not get machines from the API, trying again in {Interval}: {Error}", options.Value.MachineRefreshInterval, ex.Message);
            return;
        }

        if (machines.Count == 0)
        {
            logger.LogInformation("The API has no machines yet. Add one with POST /api/lines/{{lineId}}/machines");
        }

        foreach (var machine in machines.Where(m => !_machines.ContainsKey(m.Id)))
        {
            logger.LogInformation("Starting machine {Code} with an ideal cycle of {Seconds} s", machine.Code, machine.IdealCycleTimeSeconds);
            _machines.Add(machine.Id, RunMachineAsync(machine, ct));
        }
    }

    private async Task RunMachineAsync(SimulatedMachine machine, CancellationToken ct)
    {
        var simulation = new MachineSimulation(
            TimeSpan.FromSeconds(machine.IdealCycleTimeSeconds),
            options.Value,
            Random.Shared);

        while (true)
        {
            var step = simulation.Next();
            await Task.Delay(step.Duration, timeProvider, ct);

            var occurredAt = timeProvider.GetUtcNow();
            var message = new MachineEventMessage(Guid.CreateVersion7(occurredAt), machine.Id, step.Kind, occurredAt);
            await publisher.PublishAsync(message, ct);

            logger.LogDebug("Machine {Code}: {Kind}", machine.Code, step.Kind);
        }
    }
}
