using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace TirelessDuty.Game;

/// <summary>Commands of the game itself. Framework thread only.</summary>
internal static unsafe class GameChat
{
    public const int Sounds = 16;

    /// <summary>Only ever commands: anything else would be said out loud.</summary>
    public static void Send(string command)
    {
        if (!command.StartsWith('/'))
            throw new ArgumentException("This isn't a command.", nameof(command));
        var text = Utf8String.FromString(command);
        try
        {
            UIModule.Instance()->ProcessChatBoxEntry(text);
        }
        finally
        {
            text->Dtor(true);
        }
    }

    /// <summary>The sounds that a chat macro can play, from 1 to 16.</summary>
    public static void Play(int sound)
    {
        if (sound is > 0 and <= Sounds)
            UIGlobals.PlayChatSoundEffect((uint)sound);
    }
}
