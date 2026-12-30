using FFXIVClientStructs.FFXIV.Client.Game;
using TirelessDuty.Core;
using Action = Lumina.Excel.Sheets.Action;

namespace TirelessDuty.Game;

/// <summary>The strong actions of the job of the moment, which take a while to come back.</summary>
internal static class Cooldowns
{
    /// <summary>In tenths of a second. Shorter ones are back by themselves, and nobody waits for the longer ones.</summary>
    private const int Shortest = 600;
    private const int Longest = 1200;

    private static uint job;
    private static int level;
    private static List<uint> actions = [];

    /// <summary>Until all of them are ready.</summary>
    public static unsafe float SecondsLeft()
    {
        if (job != Player.JobId || level != Player.Level)
            (job, level, actions) = (Player.JobId, Player.Level, Find());
        var manager = ActionManager.Instance();
        var left = 0f;
        foreach (var action in actions)
        {
            if (manager->IsRecastTimerActive(ActionType.Action, action))
                left = Math.Max(left, manager->GetRecastTime(ActionType.Action, action) - manager->GetRecastTimeElapsed(ActionType.Action, action));
        }

        return left;
    }

    private static List<uint> Find()
    {
        var own = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault(Player.JobId);
        var parent = own?.ClassJobParent.RowId ?? 0;
        return
        [
            .. Svc.Data.GetExcelSheet<Action>()
                .Where(x => x.IsPlayerAction && !x.IsPvP && x.Recast100ms is >= Shortest and <= Longest && x.ClassJobLevel <= Player.Level &&
                            (x.ClassJob.RowId == Player.JobId || parent != 0 && x.ClassJob.RowId == parent))
                .Select(x => x.RowId),
        ];
    }
}
