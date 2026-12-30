using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace TirelessDuty.Game;

/// <param name="Id">The row in the list of blue magic, which isn't the action.</param>
internal sealed record BlueSpell(uint Id, int Number, string Name, uint Action, uint Unlock);

/// <summary>The spells of the blue mage. Framework thread only.</summary>
internal static unsafe class BlueMagic
{
    public static IReadOnlyList<BlueSpell> Spells => field ??= [.. Svc.Data.GetExcelSheet<AozAction>()
        .Where(x => x.Rank != 0 && x.Action.IsValid)
        .Select(x => new BlueSpell(x.RowId, Svc.Data.GetExcelSheet<AozActionTransient>().GetRow(x.RowId).Number,
            x.Action.Value.Name.ExtractText(), x.Action.RowId, x.Action.Value.UnlockLink.RowId))
        .Where(x => x.Number > 0).OrderBy(x => x.Number)];

    public static bool Knows(uint id) =>
        Spells.FirstOrDefault(x => x.Id == id) is { } spell && UIState.Instance()->IsUnlockLinkUnlockedOrQuestCompleted(spell.Unlock);

    /// <summary>The spells that are set, by row, with a zero for each empty place.</summary>
    public static uint[] Loadout()
    {
        var actions = ActionManager.Instance()->BlueMageActions;
        var ids = new uint[actions.Length];
        for (var i = 0; i < ids.Length; i++)
        {
            var action = actions[i];
            ids[i] = action == 0 ? 0 : Spells.FirstOrDefault(x => x.Action == action)?.Id ?? 0;
        }

        return ids;
    }

    public static void Set(IEnumerable<uint> ids)
    {
        var actions = stackalloc uint[ActionManager.Instance()->BlueMageActions.Length];
        var i = 0;
        foreach (var id in ids.Take(ActionManager.Instance()->BlueMageActions.Length))
            actions[i++] = Knows(id) ? Spells.First(x => x.Id == id).Action : 0;
        ActionManager.Instance()->SetBlueMageActions(actions);
    }
}
