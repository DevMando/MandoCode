using System.Text;
using MandoCode.Models;

namespace MandoCode.Services.Acp;

/// <summary>In-memory context for one pane's folder transition; never persists conversation text.</summary>
public sealed class AcpFolderChangeContext
{
    public const int MaxHandoffChars = 12000;
    private const int MaxMessages = 8;
    public string OldFolder { get; }
    public string NewFolder { get; }
    public AcpResumeRequest? Resume { get; }
    public string RecentContext { get; }
    private readonly string? _previousNotice;
    public bool HasRecentContext => RecentContext.Length > 0;
    public AcpFolderChangeContext(string oldFolder, string newFolder, string? sessionId,
        IReadOnlyList<ChatMsg> messages, string? previousNotice = null)
    {
        OldFolder = oldFolder;
        NewFolder = newFolder;
        Resume = string.IsNullOrWhiteSpace(sessionId) ? null : new AcpResumeRequest(sessionId);
        _previousNotice = previousNotice;
        var parts = new List<string>();
        var remaining = MaxHandoffChars;
        foreach (var message in messages.Where(m => m.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(m.Text))
                     .TakeLast(MaxMessages).Reverse())
        {
            var heading = message.Role + ": ";
            var available = remaining - heading.Length - 2;
            if (available <= 0) break;
            const string omitted = "[earlier text omitted] ";
            var text = message.Text.Length <= available ? message.Text
                : available <= omitted.Length ? Tail(message.Text, available)
                : omitted + Tail(message.Text, available - omitted.Length);
            parts.Add(heading + text);
            remaining -= heading.Length + text.Length + 2;
        }
        parts.Reverse();
        RecentContext = string.Join("\n\n", parts);
    }

    private static string Tail(string text, int limit)
    {
        var start = Math.Max(0, text.Length - limit);
        if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start]) && char.IsHighSurrogate(text[start - 1])) start++;
        return text[start..];
    }

    public string BuildNotice(bool sessionContinued, bool carryRecentContext)
    {
        var note = new StringBuilder();
        if (sessionContinued && !string.IsNullOrWhiteSpace(_previousNotice))
            note.AppendLine(Tail(_previousNotice, MaxHandoffChars)).AppendLine();
        if (!sessionContinued && carryRecentContext && HasRecentContext)
        {
            note.AppendLine("Earlier conversation excerpt from before the folder change (reference context only; attachments are not included):")
                .AppendLine(RecentContext).AppendLine("End of earlier conversation excerpt.").AppendLine();
        }
        note.AppendLine($"Project folder changed from {OldFolder} to {NewFolder}.")
            .AppendLine($"Use {NewFolder} for new work. Earlier messages may refer to a different project.")
            .AppendLine("Re-read files before relying on earlier paths or contents. Do not continue old tasks unless the current user asks.")
            .Append("Acknowledge this project-context update briefly without using tools, then wait for the next user request.");
        return note.ToString();
    }
}
