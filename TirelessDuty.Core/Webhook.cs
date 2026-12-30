using System.Text.Json;

namespace TirelessDuty.Core;

/// <summary>Messages to a channel of the player's own Discord server.</summary>
public static class Webhook
{
    private const int Longest = 1900;

    private static readonly string[] Hosts = ["discord.com", "discordapp.com", "canary.discord.com", "ptb.discord.com"];

    /// <summary>Why nothing can be sent there, or null.</summary>
    public static string? FindProblem(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        Hosts.Contains(uri.Host) && uri.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal)
            ? null
            : "This isn't a webhook of Discord. It starts with https://discord.com/api/webhooks/";

    /// <summary>Never calls anyone by an @ in the text.</summary>
    public static string Write(string text) => JsonSerializer.Serialize(new
    {
        username = "Tireless Duty",
        content = text.Length > Longest ? text[..Longest] : text,
        allowed_mentions = new { parse = Array.Empty<string>() },
    });
}
