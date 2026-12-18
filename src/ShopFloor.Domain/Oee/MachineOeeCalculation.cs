using ShopFloor.Domain.MachineEvents;

namespace ShopFloor.Domain.Oee;

public sealed record MachineOee(int GoodParts, int ScrappedParts, OeeFactors Factors);

/// <summary>
/// Calculates the OEE of one machine from its events. Events are added one by one in the order
/// they occurred, so a long period does not have to fit in memory.
/// </summary>
public sealed class MachineOeeCalculation
{
    private readonly Period _period;
    private readonly TimeSpan _idealCycleTime;

    private DateTimeOffset _lastEventAt;
    private DateTimeOffset? _downSince;
    private TimeSpan _downtime;
    private int _goodParts;
    private int _scrappedParts;

    /// <param name="lastEventBefore">
    /// The machine's last event before the period. It tells whether the machine was already down when the period started.
    /// </param>
    public MachineOeeCalculation(Period period, TimeSpan idealCycleTime, MachineEventType? lastEventBefore)
    {
        _period = period;
        _idealCycleTime = idealCycleTime;
        _lastEventAt = period.From;
        _downSince = lastEventBefore == MachineEventType.DowntimeStarted ? period.From : null;
    }

    public void Add(MachineEventType type, DateTimeOffset occurredAt)
    {
        if (occurredAt < _lastEventAt || occurredAt >= _period.To)
        {
            throw new ArgumentException("Events must be inside the period and in the order they occurred.", nameof(occurredAt));
        }

        _lastEventAt = occurredAt;

        switch (type)
        {
            case MachineEventType.DowntimeStarted:
                // A second start without an end in between changes nothing
                _downSince ??= occurredAt;
                break;

            case MachineEventType.DowntimeEnded:
                EndDowntime(occurredAt);
                break;

            // A machine that makes parts is running, even if the end of its downtime was never reported
            case MachineEventType.PartProduced:
                EndDowntime(occurredAt);
                _goodParts++;
                break;

            case MachineEventType.PartScrapped:
                EndDowntime(occurredAt);
                _scrappedParts++;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown machine event type.");
        }
    }

    public MachineOee GetResult()
    {
        // Downtime that is still going on counts up to the end of the period
        var downtime = _downtime + (_period.To - _downSince ?? TimeSpan.Zero);

        return new MachineOee(
            _goodParts,
            _scrappedParts,
            new OeeFactors(
                PlannedTime: _period.Duration,
                RunTime: _period.Duration - downtime,
                IdealTime: _idealCycleTime * (_goodParts + _scrappedParts),
                IdealGoodTime: _idealCycleTime * _goodParts));
    }

    private void EndDowntime(DateTimeOffset at)
    {
        if (_downSince is { } since)
        {
            _downtime += at - since;
            _downSince = null;
        }
    }
}
