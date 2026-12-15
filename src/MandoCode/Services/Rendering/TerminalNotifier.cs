using MandoCode.Models;

namespace MandoCode.Services;

/// <summary>
/// Raises a desktop notification through the terminal itself: OSC 9 where it is understood,
/// otherwise BEL. No OS-specific code is involved; the terminal decides how to show it.
/// </summary>
public sealed class TerminalNotifier(
    Func<string, string?>? environment = null, Func<bool>? isTerminal = null, TimeProvider? time = null)
{
    /// <summary>A response finishing sooner than this is assumed to still be watched.</summary>
    public static readonly TimeSpan LongResponse = TimeSpan.FromSeconds(30);
    private const int MaxLength = 120;

    public TimeProvider Time { get; } = time ?? TimeProvider.System;

    public void Notify(MandoCodeConfig config, string message)
    {
        if (!config.EnableNotifications || !(isTerminal?.Invoke() ?? !Console.IsOutputRedirected)) return;
        TuiConsole.WriteTerminalControl(SupportsOsc9(environment ?? Environment.GetEnvironmentVariable)
            ? $"\u001b]9;{Sanitize(message)}\u0007"
            : "\u0007");
    }

    /// <summary>
    /// WezTerm, iTerm2, Ghostty and kitty show OSC 9 as a notification. Other terminals ignore it
    /// or give OSC 9 another meaning (ConEmu and Windows Terminal), so they get a bell instead.
    /// </summary>
    internal static bool SupportsOsc9(Func<string, string?> environment) =>
        environment("TERM_PROGRAM") is "WezTerm" or "iTerm.app" or "ghostty"
        || environment("TERM") is "xterm-kitty" or "xterm-ghostty";

    /// <summary>
    /// Keeps the message inside its escape sequence and short. The fixed prefix also stops it
    /// from being read as a numbered OSC 9 command such as "4;" (progress).
    /// </summary>
    internal static string Sanitize(string message)
    {
        var text = "MandoCode: " + new string(message.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (text.Length <= MaxLength) return text;
        var length = char.IsHighSurrogate(text[MaxLength - 2]) ? MaxLength - 2 : MaxLength - 1;
        return text[..length] + "…";
    }
}
