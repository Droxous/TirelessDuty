using TirelessDuty.Core;

namespace TirelessDuty.Driving;

/// <summary>What the Party Finder is watched for.</summary>
public sealed class PartySettings
{
    public PartyWish Wish { get; set; } = new();

    /// <summary>In seconds.</summary>
    public int LookEvery { get; set; } = 30;

    /// <summary>In minutes.</summary>
    public int StopAfter { get; set; } = 30;

    public bool Sound { get; set; } = true;

    /// <summary>Also those parties for the duty that don't fit, with the reason.</summary>
    public bool ShowOthers { get; set; }
}
