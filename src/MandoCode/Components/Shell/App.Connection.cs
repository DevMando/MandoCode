using MandoCode.Models;
using MandoCode.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MandoCode.Components;

/// <summary>The startup choice about Ollama, and the connection that was put off until needed.</summary>
public partial class App
{
    // True from a "when needed" startup until the first connection attempt.
    private bool _connectionDeferred;
    private bool _mcpPrepared;
    // Shows the wizard select as a centered dialog instead of inline above the footer.
    private bool _startupQuestionOpen;

    /// <summary>True to connect now, false to wait until needed, null if the pane closed.</summary>
    private Task<bool?> ResolveOllamaStartupAsync() =>
        (Pane?.Services ?? Services).GetRequiredService<OllamaStartupGate>()
            .ResolveAsync(Config.OllamaStartup, Config.AcpAgents.Count > 0, AskOllamaStartupAsync);

    private async Task<bool?> AskOllamaStartupAsync()
    {
        // HomeView would claim a connection is in progress while the question is still open.
        _setupActive = true;
        _startupQuestionOpen = true;
        try
        {
            var answer = await WizardPromptSelectCoreAsync("Connect to Ollama on startup?",
                new[] { "Yes — check the connection and start Ollama automatically", "No — connect only when needed" },
                liveTitle: true);
            if (_paneStopped) return null;

            var connect = !answer.StartsWith("No", StringComparison.Ordinal);
            // "Ask every time" stays as it is; only the first answer ever is saved.
            if (Config.OllamaStartup is null)
                ModelDefaults.SetOllamaStartup(connect ? MandoCodeConfig.OllamaStartupAlways : MandoCodeConfig.OllamaStartupWhenNeeded,
                    AllAgentConfigs());
            return connect;
        }
        finally
        {
            _setupActive = false;
            _startupQuestionOpen = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private IEnumerable<MandoCodeConfig> AllAgentConfigs() => Pane is null ? new[] { Config } :
        (Pane.Workspace.Registry?.Workspaces.SelectMany(w => w.Panes) ?? Pane.Workspace.Panes)
            .Select(p => p.Services.GetRequiredService<MandoCodeConfig>());

    /// <summary>Model check and MCP start, which need to run once a connection exists.</summary>
    private async Task PrepareConnectedAgentAsync()
    {
        await ValidateCurrentModelAsync();
        if (_mcpPrepared) return;
        _mcpPrepared = true;
        await InitializeMcpAsync();
    }

    /// <summary>Connects if startup put it off. False only when that attempt fails.</summary>
    private async Task<bool> ConnectIfDeferredAsync()
    {
        if (!_connectionDeferred) return true;
        await HandleRetryCommandAsync();
        return _isConnected && !_modelError;
    }

    private void EndConnectionDeferral()
    {
        _connectionDeferred = false;
        AI.DeferModelInspection = false;
    }
}
