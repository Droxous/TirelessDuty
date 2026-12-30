using System.Text.Json;
using TirelessDuty.Core;

namespace TirelessDuty.UI;

/// <summary>The language of the plugin. The names of duties, jobs and items come from the game and are in its language anyway.</summary>
internal static class Language
{
    private const string English = "en";

    /// <summary>Empty is the one that is chosen for Dalamud.</summary>
    public static readonly (string Code, string Name)[] All =
        [("", "Like Dalamud"), (English, "English"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español"), ("ja", "日本語")];

    private static Translator? translator;
    private static string current = English;

    /// <param name="chosen">One of the codes above.</param>
    public static void Use(string chosen)
    {
        var code = chosen.Length > 0 ? chosen : Svc.PluginInterface.UiLanguage;
        if (code == current)
            return;
        current = code;
        using var file = typeof(Language).Assembly.GetManifestResourceStream($"TirelessDuty.Languages.{code}.json");
        translator = file is null ? null : new Translator(JsonSerializer.Deserialize<Dictionary<string, string>>(file)!, code == "de");
    }

    /// <summary>The text in the language of the player.</summary>
    public static string Of(string english) => translator is null ? english : translator.Translate(english);
}
