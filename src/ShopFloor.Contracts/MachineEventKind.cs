namespace ShopFloor.Contracts;

public enum MachineEventKind
{
    /// <summary>A cycle finished with a good part.</summary>
    PartProduced,

    /// <summary>A cycle finished with a defective part.</summary>
    PartScrapped,

    DowntimeStarted,
    DowntimeEnded,
}
