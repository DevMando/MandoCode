using System.Globalization;
using MandoCode.Acp.Client;
using MandoCode.Acp.Protocol;
using MandoCode.Acp.Transport;
using MandoCode.Models;
using Spectre.Console;

namespace MandoCode.Services.Acp;

public sealed record AcpSessionSelection(bool Proceed, string? SessionId = null, string? Error = null);

/// <summary>Read-only discovery and selection before the current pane is changed.</summary>
public static class AcpSessionPicker
{
    public const int Limit = 100;
    public static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 1024 && !id.Any(char.IsControl);

    public static async Task<IReadOnlyList<SessionInfo>?> DiscoverAsync(string name, AcpAgentConfig config, string folder,
        AcpAgentLauncher launcher, Func<AcpLaunchPlan, Task<bool>> confirm, CancellationToken cancellationToken)
    {
        var plan = launcher.Prepare(name, config, folder);
        if (!await launcher.EnsureTrustedAsync(plan, confirm).ConfigureAwait(false))
            throw new OperationCanceledException("Agent launch declined.");
        var stderr = new StderrLog();
        var transport = AcpProcessTransport.Start(plan.Spec, plan.Resolved, stderr);
        await using var client = new AcpClient(transport, new DenyAllClientHandler(), new AcpClientOptions
        {
            ClientName = "MandoCode-session-picker", StartupTimeout = TimeSpan.FromSeconds(config.StartupTimeoutSeconds)
        });
        await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        if (!client.Initialized!.AgentCapabilities.SessionCapabilities.CanList()) return null;
        return await client.ListSessionsAsync(folder, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public static async Task<AcpSessionSelection> ChooseAsync(IReadOnlyList<SessionInfo>? sessions, string folder,
        string? remembered, IAcpChoicePrompt prompt, Action<string> notice)
    {
        if (sessions is null)
        {
            notice("This agent does not support choosing sessions. Using its last remembered session for this folder.");
            return new(true, ValidId(remembered) ? remembered : null);
        }
        var matching = sessions.Where(s => AcpPaths.SameFolder(s.Cwd, folder) && ValidId(s.SessionId))
            .DistinctBy(s => s.SessionId).OrderByDescending(s => s.UpdatedAt, StringComparer.Ordinal).Take(Limit).ToArray();
        if (matching.Length == 0)
        {
            notice("No sessions found for this folder. Starting a new conversation.");
            return new(true);
        }
        if (matching.Length == 1) return new(true, matching[0].SessionId);
        // The opaque id is only the selection value; titles and dates are separate display fields.
        var choices = matching.Select(s => new AcpChoice(s.SessionId, Color.Grey,
            Clean(s.Title, 120, "Untitled conversation"), FormatDate(s.UpdatedAt))).ToArray();
        var selected = await prompt.ChooseAsync("Continue an ACP session in this folder:", choices,
            Math.Max(0, Array.FindIndex(matching, s => s.SessionId == remembered))).ConfigureAwait(false);
        var index = Array.FindIndex(choices, c => c.Label == selected);
        return index < 0 ? new(false) : new(true, matching[index].SessionId);
    }

    public static string FormatDate(string? value, TimeZoneInfo? timeZone = null)
    {
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return "Date unavailable";
        return TimeZoneInfo.ConvertTime(date, timeZone ?? TimeZoneInfo.Local).ToString("MMM d · h:mm tt", CultureInfo.InvariantCulture);
    }

    private static string Clean(string? value, int limit, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray());
        return text.Length > limit ? text[..limit] + "…" : text;
    }
}

/// <summary>Metadata for the dedicated session panel; ids remain in choice values, never its visible rows.</summary>
public sealed record AcpSessionPickerState(string AgentName, string Folder, IReadOnlyList<AcpChoice> Choices);

public sealed class AcpSessionChoicePrompt(ApprovalPromptGate gate, ApprovalSelectCoordinator menu,
    Func<IDisposable> suppressKeys, string agentName, string folder) : IAcpChoicePrompt
{
    public async Task<string?> ChooseAsync(string heading, IReadOnlyList<AcpChoice> choices, int initialIndex = 0)
    {
        using var hold = await gate.AcquireAsync();
        using (suppressKeys())
        {
            var answer = await menu.RequestAsync(choices.Select(c => new ApprovalSelectCoordinator.Option(c.Label, c.Color)).ToArray(),
                cancelOnEscape: true, initialIndex: initialIndex, sessionPicker: new(agentName, folder, choices));
            return string.IsNullOrEmpty(answer) ? null : answer;
        }
    }
}
