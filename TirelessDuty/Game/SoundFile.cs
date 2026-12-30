using System.Runtime.InteropServices;

namespace TirelessDuty.Game;

/// <summary>Plays a sound of the player's own, with what Windows brings along for it.</summary>
internal static partial class SoundFile
{
    private const string Alias = "tirelessduty";

    /// <summary>Returns why it can't be played, or null. Always to be called from the same thread, which is the framework's.</summary>
    /// <param name="volume">In percent.</param>
    public static string? Play(string file, int volume)
    {
        // Quotes would end the name in the middle of the command.
        if (file.Contains('"') || !File.Exists(file))
            return "This file doesn't exist.";
        Stop();
        if (Send($"open \"{file}\" type mpegvideo alias {Alias}") != 0)
            return "Windows can't play this file. MP3 and WAV work.";
        Send($"setaudio {Alias} volume to {Math.Clamp(volume, 0, 100) * 10}");
        return Send($"play {Alias}") == 0 ? null : "Windows can't play this file.";
    }

    public static void Stop() => Send($"close {Alias}");

    private static int Send(string command) => SendToPlayer(command, 0, 0, 0);

    [LibraryImport("winmm.dll", EntryPoint = "mciSendStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SendToPlayer(string command, nint answer, int length, nint window);
}
