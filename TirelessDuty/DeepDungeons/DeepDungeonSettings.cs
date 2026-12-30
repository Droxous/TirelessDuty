namespace TirelessDuty.DeepDungeons;

/// <summary>How the deep dungeons are played.</summary>
public sealed class DeepDungeonSettings
{
    /// <summary>Which of the two saves is used. Counts from 1.</summary>
    public int Save { get; set; } = 1;

    /// <summary>
    /// Whether a save may be deleted to begin again. That only ever happens to one that was played to the end of an entry right before.
    /// </summary>
    public bool StartsOver { get; set; }

    /// <summary>Sees every room and fights everyone, for the experience.</summary>
    public bool Clears { get; set; }

    /// <summary>In percent.</summary>
    public int RestBelow { get; set; } = 70;

    public bool OpenGold { get; set; } = true;

    public bool OpenSilver { get; set; } = true;

    public bool OpenBronze { get; set; } = true;

    public bool AvoidMimics { get; set; } = true;

    public bool AvoidTraps { get; set; } = true;

    public bool UsePomanders { get; set; } = true;

    public bool UsePotions { get; set; } = true;
}
