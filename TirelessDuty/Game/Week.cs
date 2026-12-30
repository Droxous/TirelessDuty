using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace TirelessDuty.Game;

/// <summary>A task of the journal for Wondrous Tails.</summary>
/// <param name="Duty">The duty it asks for, or zero when any of several will do.</param>
/// <param name="HasSticker">Whether the sticker for it is still to be taken.</param>
internal sealed record WonderTask(string Text, uint Duty, bool IsDone, bool HasSticker);

/// <summary>Everything the game gives back each day or week. Framework thread only.</summary>
internal static unsafe class Week
{
    private const int WonderTasks = 16;
    private const uint OneDuty = 0;

    public const int DeliveriesEach = 12;
    public const int TribalQuestsEach = 12;
    public const int StickersNeeded = 9;

    public static int DeliveriesLeft => SatisfactionSupplyManager.Instance()->GetRemainingAllowances();

    public static int TribalQuestsLeft => (int)QuestManager.Instance()->GetBeastTribeAllowance();

    public static bool HasJournal => PlayerState.Instance()->HasWeeklyBingoJournal && !PlayerState.Instance()->IsWeeklyBingoExpired();

    public static int Stickers => PlayerState.Instance()->WeeklyBingoNumPlacedStickers;

    public static List<WonderTask> Wonders(Catalog catalog)
    {
        var tasks = new List<WonderTask>();
        var orders = Svc.Data.GetExcelSheet<WeeklyBingoOrderData>();
        for (var i = 0; i < WonderTasks; i++)
        {
            if (orders.GetRowOrDefault(PlayerState.Instance()->WeeklyBingoOrderData[i]) is not { } order)
                continue;
            var duty = order.Type == OneDuty ? catalog.DutyOf(order.Data.RowId) : null;
            var text = duty?.Name ?? order.Text.ValueNullable?.Description.ExtractText() ?? "";
            var status = PlayerState.Instance()->GetWeeklyBingoTaskStatus(i);
            tasks.Add(new WonderTask(text, duty?.Id ?? 0, status != PlayerState.WeeklyBingoTaskStatus.Open, status == PlayerState.WeeklyBingoTaskStatus.Claimable));
        }

        return tasks;
    }

    /// <summary>The entries of the challenge log that the player has.</summary>
    public static List<(string Name, string Description, bool IsDone)> Challenges() =>
    [
        .. Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ContentsNote>().Where(x => !x.Name.IsEmpty && x.LevelUnlock <= Player.Level && (x.ReqUnlock.RowId == 0 || Catalog.IsQuestDone(x.ReqUnlock.RowId)))
            .Select(x => (x.Name.ExtractText(), x.Description.ExtractText(), FFXIVClientStructs.FFXIV.Client.Game.UI.ContentsNote.Instance()->IsContentNoteComplete((int)x.RowId))),
    ];
}
