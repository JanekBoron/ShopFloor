namespace ShopFloor.Domain.Oee;

/// <summary>A span of time in UTC. Includes <see cref="From"/>, excludes <see cref="To"/>, so neighbouring periods never share an event.</summary>
public sealed record Period
{
    public Period(DateTimeOffset from, DateTimeOffset to)
    {
        if (to <= from)
        {
            throw new ArgumentException("A period must end after it starts.", nameof(to));
        }

        From = from.ToUniversalTime();
        To = to.ToUniversalTime();
    }

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public TimeSpan Duration => To - From;

    /// <summary>
    /// The part that has already passed, or null if the period has not started.
    /// Without this, the rest of a shift in progress would count as lost time.
    /// </summary>
    public Period? ElapsedAt(DateTimeOffset now) =>
        now <= From ? null : now >= To ? this : new Period(From, now);
}
