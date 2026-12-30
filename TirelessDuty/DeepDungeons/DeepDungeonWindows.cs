using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.DeepDungeons;

/// <summary>What the game says at one of the entrances, in the language of the client.</summary>
internal sealed class DeepDungeonTalk
{
    /// <summary>One for each floor that a new save can start on, in the same order.</summary>
    private static readonly string[] FloorChoices = ["ENTER_A1", "ENTER_A2", "ENTER_A4", "ENTER_A5", "ENTER_A6"];

    /// <summary>The number of a dungeon leads to the talk of whoever stands at its entrance.</summary>
    private static readonly string[] Sheets =
        ["custom/008/CtsDdd1Entrance_00821", "custom/008/CtsDdd2Entrance_00824", "custom/008/CtsDdd3Entrance_00817", "custom/009/CtsDdd4Entrance_00942"];

    private readonly Dictionary<string, string> texts;

    public DeepDungeonTalk(int dungeon) => this.texts = Svc.Data.GetExcelSheet<Lumina.Excel.RawRow>(name: Sheets[dungeon - 1])
        .Select(x => (Key: x.ReadStringColumn(0).ExtractText(), Text: Clean(x.ReadStringColumn(1).ExtractText())))
        .Where(x => x.Text.Length > 0).GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.First().Text);

    public bool IsEnter(string shown) => this.Is(shown, "START_MENU_ENTER");

    public bool IsReset(string shown) => this.Is(shown, "START_MENU_RESET");

    /// <summary>Everyone comes along from the start. The other choice fills the party with strangers.</summary>
    public bool IsFixedParty(string shown) => this.Is(shown, "ENTER_MENU_FIXED");

    /// <param name="place">Of the floor, among those a new save can start on.</param>
    public bool IsFloor(string shown, int place) => place >= 0 && place < FloorChoices.Length && this.Is(shown, FloorChoices[place]);

    /// <summary>Questions that change nothing but the way in.</summary>
    public bool IsHarmless(string question) => this.Is(question, "ENTER_SOLO") || this.Is(question, "ENTER_FIXED_Q");

    /// <summary>The menu leaves out the end of a sentence.</summary>
    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', '。', ' ');

    /// <summary>Some of the keys have more in front.</summary>
    private bool Is(string shown, string key) =>
        this.texts.Any(x => x.Key.EndsWith("_" + key, StringComparison.Ordinal) && x.Value.Equals(Clean(shown), StringComparison.OrdinalIgnoreCase));
}

/// <summary>The windows at the entrance. Which numbers they take is known from HoardFarm (MIT) and other plugins.</summary>
internal static class DeepDungeonWindows
{
    public const string Menu = "DeepDungeonMenu";
    public const string Saves = "DeepDungeonSaveData";

    /// <summary>Comes up when ten floors are over.</summary>
    public const string Result = "DeepDungeonResult";

    private const int EnterLine = 0;

    /// <summary>What goes along with the number of a save to delete it.</summary>
    private const int Delete = 2;

    /// <summary>"Select data to reset."</summary>
    private const uint ResetTitle = 10464;

    /// <summary>"Proceed and your save data will be deleted..."</summary>
    private const uint ResetQuestion = 10412;

    /// <summary>"You are not starting from floor 1..." and "Party KO count for this save data is more than zero..."</summary>
    private static readonly uint[] HarmlessQuestions = [10482, 10483];

    /// <summary>Whether a click on a save would delete it.</summary>
    public static bool IsResetting => Texts(Saves).Any(x => GameUi.Matches(x, ResetTitle));

    public static bool AsksToReset(string question) => GameUi.Matches(question, ResetQuestion);

    public static bool IsHarmless(string question) => HarmlessQuestions.Any(x => GameUi.Matches(question, x));

    public static void Enter() => GameUi.Send(Menu, EnterLine);

    /// <summary>Returns false when the line isn't there.</summary>
    public static bool OpenReset(DeepDungeonTalk talk)
    {
        // The lines are answered by their number, which starts at the first one.
        var lines = Texts(Menu).ToList();
        var (first, line) = (lines.FindIndex(talk.IsEnter), lines.FindIndex(talk.IsReset));
        return first >= 0 && line > first && GameUi.Send(Menu, line - first);
    }

    public static void Use(int save) => GameUi.Send(Saves, save);

    /// <summary>The game asks before it does it.</summary>
    public static void AskToReset(int save) => GameUi.Send(Saves, save, Delete);

    private static IEnumerable<string> Texts(string window)
    {
        for (var i = 0; i < GameUi.ValueCount(window); i++)
        {
            if (GameUi.Text(window, i) is { Length: > 0 } text)
                yield return text;
        }
    }
}
