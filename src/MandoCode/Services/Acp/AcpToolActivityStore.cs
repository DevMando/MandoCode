using MandoCode.Acp.Protocol;
using Spectre.Console.Rendering;

namespace MandoCode.Services.Acp;

/// <summary>Per-pane, per-turn mapping from ACP ids to persistent transcript rows.</summary>
public sealed class AcpToolActivityStore(Action<AcpToolActivity, bool> publish)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, AcpToolActivity> _calls = new(StringComparer.Ordinal);
    private bool _ended;
    private readonly HashSet<AcpToolActivity> _hostTerminals = [];
    private readonly Dictionary<string, AgentTerminalSnapshot> _terminals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<AcpToolActivity>> _terminalTargets = new(StringComparer.Ordinal);

    public void TrackHostTerminal(string id, string command)
    {
        lock (_gate)
        {
            var callId = "host-terminal-" + id;
            Apply(new ToolCall { ToolCallId = callId, Title = "Run " + command, Kind = "execute", Status = ToolCallStatuses.InProgress,
                Content = [new TerminalToolCallContent { TerminalId = id }] });
            if (!_calls.TryGetValue(callId, out var activity)) return;
            if (_terminals.TryGetValue(id, out var terminal) && terminal.Finished)
                activity.Update(activity.Snapshot with { Status = TerminalStatus(terminal) });
            else _hostTerminals.Add(activity);
            publish(activity, false);
        }
    }
    private static string TerminalStatus(AgentTerminalSnapshot snapshot) => !snapshot.Finished ? "Running"
        : snapshot.StopReason is "Stopped" or "Released" or "Cancelled" or "Agent stopped" ? "Cancelled"
        : snapshot.StopReason is not null ? "Interrupted" : snapshot.ExitCode == 0 ? "Completed" : "Failed";

    public void TerminalChanged(AgentTerminalSnapshot snapshot)
    {
        lock (_gate)
        {
            if (snapshot.Output.Length > TextLimit)
            {
                var start = snapshot.Output.Length - TextLimit;
                if (char.IsLowSurrogate(snapshot.Output[start])) start++;
                snapshot = snapshot with { Output = snapshot.Output[start..], Truncated = true };
            }
            _terminals[snapshot.Id] = snapshot;
            if (_terminalTargets.TryGetValue(snapshot.Id, out var targets))
                foreach (var activity in targets)
                {
                    var old = activity.Snapshot;
                    activity.Update(old with
                    {
                        Status = _hostTerminals.Contains(activity) ? TerminalStatus(snapshot) : old.Status,
                        Terminals = old.Terminals.Where(t => t.Id != snapshot.Id).Append(snapshot).ToArray(),
                        OutputUnavailable = _terminalTargets.Any(pair => pair.Value.Contains(activity) && !_terminals.ContainsKey(pair.Key))
                    });
                    if (snapshot.Finished) _hostTerminals.Remove(activity);
                    publish(activity, false);
                }
            // Completed transcript rows retain their own final snapshots; the lookup cache stays bounded.
            while (_terminals.Count > 64)
            {
                var victim = _terminals.FirstOrDefault(pair => pair.Value.Finished && pair.Key != snapshot.Id);
                if (victim.Key is null) break;
                _terminals.Remove(victim.Key);
                _terminalTargets.Remove(victim.Key);
            }
        }
    }
    private const int TextLimit = 32_000;

    public void BeginTurn()
    {
        lock (_gate) { _calls.Clear(); _ended = false; }
    }

    private AcpToolActivity Get(string id, out bool added)
    {
        added = !_calls.TryGetValue(id, out var activity);
        if (added) _calls[id] = activity = new AcpToolActivity(id);
        return activity!;
    }

    public void Apply(ToolCallBase update)
    {
        lock (_gate)
        {
            if (_ended) return;
            var activity = Get(update.ToolCallId, out var added);
            var old = activity.Snapshot;
            var status = IsFinal(old.Status) ? old.Status : update.Status switch
            {
                ToolCallStatuses.Completed => "Completed",
                ToolCallStatuses.Failed => "Failed",
                ToolCallStatuses.InProgress => "Running",
                ToolCallStatuses.Pending => "Pending",
                _ => old.Status
            };
            if (old.Status == "Awaiting approval" && status is "Pending" or "Running") status = old.Status;
            var output = old.Output.ToList();
            void AddOutput(string text)
            {
                if (output.Contains(text, StringComparer.Ordinal)) return;
                var remaining = TextLimit - output.Sum(value => value.Length);
                if (remaining > 0 && output.Count < 32) output.Add(Clip(text, remaining));
            }
            foreach (var content in update.Content ?? [])
                if (content is ContentToolCallContent { Content: TextContent text }) AddOutput(text.Text);
            if (update.RawOutput is { } raw) AddOutput(raw.ToString());
            var terminals = old.Terminals.ToDictionary(t => t.Id, StringComparer.Ordinal);
            foreach (var terminal in (update.Content ?? []).OfType<TerminalToolCallContent>())
            {
                if (!_terminalTargets.TryGetValue(terminal.TerminalId, out var targets))
                    _terminalTargets[terminal.TerminalId] = targets = [];
                if (!targets.Contains(activity)) { if (targets.Count >= 64) targets.RemoveAt(0); targets.Add(activity); }
                if (_terminals.TryGetValue(terminal.TerminalId, out var snapshot)) terminals[terminal.TerminalId] = snapshot;
            }
            activity.Update(old with
            {
                Terminals = terminals.Values.ToArray(),
                Title = string.IsNullOrWhiteSpace(update.Title) ? old.Title : Clip(update.Title, TextLimit),
                Kind = update.Kind ?? old.Kind,
                Status = status,
                Input = update.RawInput is { } input ? Clip(input.ToString(), TextLimit) : old.Input,
                Output = output.ToArray(),
                OutputUnavailable = _terminalTargets.Any(pair => pair.Value.Contains(activity) && !_terminals.ContainsKey(pair.Key))
            });
            publish(activity, added);
        }
    }

    public void Detail(string id, IRenderable detail)
    {
        lock (_gate)
        {
            if (_ended || !_calls.TryGetValue(id, out var activity)) return;
            var old = activity.Snapshot;
            if (old.Details.Count >= 32) return;
            activity.Update(old with { Details = old.Details.Append(detail).ToArray() });
            publish(activity, false);
        }
    }

    public void Permission(string id, bool? allowed)
    {
        lock (_gate)
        {
            if (_ended) return;
            var activity = Get(id, out var added);
            var old = activity.Snapshot;
            if (IsFinal(old.Status)) return;
            activity.Update(old with { Status = allowed is null ? "Awaiting approval" : allowed.Value ? "Pending" : "Permission denied" });
            publish(activity, added);
        }
    }

    public void EndTurn(string status)
    {
        lock (_gate)
        {
            _ended = true;
            foreach (var activity in _calls.Values)
            {
                if (_hostTerminals.Contains(activity) || IsFinal(activity.Snapshot.Status)) continue;
                activity.Update(activity.Snapshot with { Status = status });
                publish(activity, false);
            }
        }
    }

    private static bool IsFinal(string status) => status is "Completed" or "Failed" or "Permission denied" or "Cancelled" or "Interrupted" or "Unfinished";
    private static string Clip(string value, int limit) => value.Length <= limit ? value : value[..Math.Max(0, limit - 1)] + "…";
}
