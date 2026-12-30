using TirelessDuty.UI;

namespace TirelessDuty.Game;

/// <summary>Tells the player something in the chat, where nobody else can read it.</summary>
internal static class Chat
{
    private const string Sender = "Tireless Duty";

    public static void Say(string text) => Svc.Chat.Print(Language.Of(text), Sender);

    public static void Complain(string text) => Svc.Chat.PrintError(Language.Of(text), Sender);
}
