using Microsoft.Extensions.DependencyInjection;
using MandoCode.Services;

namespace MandoCode.Components;

public partial class App
{
    private int _responseDepth;
    private bool _responseDismissed;

    private TerminalNotifier? Notifier => (Pane?.Services ?? Services).GetService<TerminalNotifier>();

    /// <summary>Notifies the user, naming this agent when more than one is open.</summary>
    private void NotifyUser(string what)
    {
        var workspaces = Pane?.Workspace.Registry?.Workspaces;
        var agents = workspaces?.Sum(workspace => workspace.Panes.Count) ?? Pane?.Workspace.Panes.Count ?? 1;
        Notifier?.Notify(Config, agents > 1 ? $"{Pane!.Name}: {what}" : what);
    }

    /// <summary>
    /// Wraps one response. A long one raises a single notification when the outermost scope ends,
    /// so follow-up turns it starts do not notify on their own. Turns answering another agent and
    /// turns the user cancelled stay silent.
    /// </summary>
    private ResponseScope TrackResponse()
    {
        if (_responseDepth++ == 0) _responseDismissed = false;
        return new(this, Notifier?.Time.GetTimestamp() ?? 0);
    }

    private readonly struct ResponseScope(App app, long started) : IDisposable
    {
        public void Dispose()
        {
            if (--app._responseDepth > 0 || app._responseDismissed || app._runningPeerRequest is not null) return;
            if (app.Notifier is not { } notifier || notifier.Time.GetElapsedTime(started) < TerminalNotifier.LongResponse) return;
            app.NotifyUser(app._lastRequestError is null ? "response finished" : "request failed");
        }
    }
}
