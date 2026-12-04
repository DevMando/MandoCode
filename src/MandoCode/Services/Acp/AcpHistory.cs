using System.Text.Json;
using System.Text;
using MandoCode.Acp.Protocol;
using MandoCode.Models;

namespace MandoCode.Services.Acp;

public sealed record AcpHistoryItem(string? Role = null, string Text = "", ToolCall? Tool = null, Plan? Plan = null);

/// <summary>Bounded, display-only replay. Never invokes tools, permissions, or the prompt loop.</summary>
public sealed class AcpHistoryCollector
{
    public const int TurnLimit = 40;
    public const int ItemLimit = 240;
    public const int TextLimit = 12000;
    private readonly object _gate = new();
    private readonly List<AcpHistoryItem> _items = [];
    private string? _role;
    private readonly StringBuilder _text = new();
    public bool Truncated { get; private set; }

    public void Add(SessionUpdate update)
    {
        lock (_gate)
        {
            var (role, text) = update switch
            {
                UserMessageChunk { Content: TextContent user } => ("user", user.Text),
                AgentMessageChunk { Content: TextContent agent } => ("assistant", agent.Text),
                _ => (null, null)
            };
            if (role is not null && text is not null)
            {
                if (_role != role) Flush();
                _role = role;
                var remaining = TextLimit - _text.Length;
                _text.Append(text.AsSpan(0, Math.Min(text.Length, remaining)));
                if (text.Length > remaining) Truncated = true;
                return;
            }
            if (update is ToolCallBase tool)
            {
                if (!AcpSessionPicker.ValidId(tool.ToolCallId)) return;
                Flush();
                var index = -1;
                for (var i = _items.Count - 1; i >= 0 && _items[i].Role != "user"; i--)
                    if (_items[i].Tool?.ToolCallId == tool.ToolCallId) { index = i; break; }
                var previous = index >= 0 ? _items[index].Tool : null;
                var merged = new ToolCall
                {
                    ToolCallId = tool.ToolCallId, Title = Cut(tool.Title ?? previous?.Title),
                    Kind = Cut(tool.Kind ?? previous?.Kind),
                    Status = Cut(tool.Status ?? previous?.Status) ?? ToolCallStatuses.Pending,
                    RawInput = BoundedJson(tool.RawInput) ?? previous?.RawInput,
                    RawOutput = BoundedJson(tool.RawOutput) ?? previous?.RawOutput,
                    Content = tool.Content is null ? previous?.Content : tool.Content.Take(8).Select(c => c switch
                    {
                        ContentToolCallContent { Content: TextContent t } => (ToolCallContent)new ContentToolCallContent { Content = new TextContent(Cut(t.Text) ?? "") },
                        DiffToolCallContent d => new DiffToolCallContent { Path = Cut(d.Path) ?? "", OldText = Cut(d.OldText), NewText = Cut(d.NewText) ?? "" },
                        _ => null
                    }).OfType<ToolCallContent>().ToArray()
                };
                var item = new AcpHistoryItem(Tool: merged);
                if (index >= 0) _items[index] = item; else _items.Add(item);
                Trim();
            }
            else if (update is Plan plan)
            {
                Flush();
                _items.Add(new(Plan: new Plan { Entries = plan.Entries.Take(30).Select(e => e with { Content = Cut(e.Content) ?? "" }).ToArray() }));
                Trim();
            }
        }
    }

    public IReadOnlyList<AcpHistoryItem> Items()
    {
        lock (_gate)
        {
            Flush();
            return _items.Where(i => i.Tool is null || i.Tool.Status is ToolCallStatuses.Completed or ToolCallStatuses.Failed).ToArray();
        }
    }

    public IReadOnlyList<ChatMsg> Messages() => Items().Where(i => i.Role is not null)
        .Select(i => new ChatMsg { Role = i.Role!, Text = i.Text }).ToArray();

    private JsonElement? BoundedJson(JsonElement? value)
    {
        if (value is not { } element) return null;
        var text = element.GetRawText();
        return text.Length <= TextLimit ? element.Clone() : JsonSerializer.SerializeToElement(Cut(text));
    }

    private string? Cut(string? text)
    {
        if (text is null || text.Length <= TextLimit) return text;
        Truncated = true;
        return text[..TextLimit] + "…";
    }

    private void Flush()
    {
        if (_role is not null && _text.ToString().Trim() is { Length: > 0 } text)
        {
            _items.Add(new(_role, text));
            Trim();
        }
        _role = null;
        _text.Clear();
    }

    private static int Size(AcpHistoryItem item) => item.Text.Length
        + (item.Tool?.Title?.Length ?? 0) + (item.Tool?.RawInput?.GetRawText().Length ?? 0) + (item.Tool?.RawOutput?.GetRawText().Length ?? 0)
        + (item.Plan?.Entries.Sum(e => e.Content.Length) ?? 0)
        + (item.Tool?.Content?.Sum(c => c switch
        {
            ContentToolCallContent { Content: TextContent t } => t.Text.Length,
            DiffToolCallContent d => d.Path.Length + (d.OldText?.Length ?? 0) + d.NewText.Length,
            _ => 0
        }) ?? 0);

    private void Trim()
    {
        var removed = false;
        while (_items.Count > ItemLimit || _items.Count(i => i.Role == "user") > TurnLimit || _items.Sum(Size) > 256000)
        {
            _items.RemoveAt(0);
            removed = Truncated = true;
        }
        // Avoid starting the visible tail halfway through an older user turn.
        if (removed && _items.Any(i => i.Role == "user"))
            while (_items.Count > 0 && _items[0].Role != "user") _items.RemoveAt(0);
    }
}
