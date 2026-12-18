namespace ShopFloor.Domain.Oee;

public enum Shift
{
    /// <summary>06:00 to 14:00.</summary>
    Morning,

    /// <summary>14:00 to 22:00.</summary>
    Afternoon,

    /// <summary>22:00 to 06:00 the next day. Belongs to the day it starts on.</summary>
    Night,
}
