using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace TirelessDuty.Plugins;

/// <summary>Rolls on loot by the rules that the player gave to LazyLoot.</summary>
internal sealed class LazyLoot
{
    public const string Name = "LazyLoot";

    /// <summary>It rolls one item after the other. Being asked again meanwhile doesn't disturb it.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(4);

    private DateTime nextAsk;

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    /// <summary>To be called all the time in a duty with others.</summary>
    public void Update(LootRoll wanted)
    {
        if (wanted == LootRoll.Nothing || DateTime.UtcNow < this.nextAsk || !IsAvailable || !IsOpen())
            return;
        this.nextAsk = DateTime.UtcNow + Pause;
        Svc.Commands.ProcessCommand($"/lazy {wanted.ToString().ToLowerInvariant()}");
    }

    /// <summary>Whether there is something that the player hasn't rolled on yet.</summary>
    public static unsafe bool IsOpen()
    {
        foreach (ref var item in Loot.Instance()->Items)
        {
            if (item.ItemId != 0 && item.RollResult == RollResult.UnAwarded && item.RollState is (RollState.UpToNeed or RollState.UpToGreed or RollState.UpToPass))
                return true;
        }

        return false;
    }
}
