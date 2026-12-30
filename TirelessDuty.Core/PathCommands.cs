namespace TirelessDuty.Core;

/// <summary>
/// The commands a path may send: own actions, and plugins that move and fight. Path files are passed around, so a path never
/// gets to talk to other players or to change anything else.
/// </summary>
public static class PathCommands
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        // Own actions, and the gestures that a few duties ask for.
        "/ac", "/action", "/bow", "/ebow", "/kneel", "/respect", "/vpose",
        "/rotation", "/wrath", "/bmrai", "/vbmai", "/bmr", "/vbm", "/tln", "/vnav", "/vnavmesh",
    };

    /// <summary>What a duty wants to hear, word for word. Nothing else is ever said.</summary>
    private static readonly HashSet<string> Phrases = ["/s I am returned!"];

    public static bool IsAllowed(string? command) =>
        command is not null && !command.Contains('\n') && !command.Contains('\r') &&
        (Phrases.Contains(command.Trim()) || Allowed.Contains(command.Trim().Split(' ')[0]));
}
