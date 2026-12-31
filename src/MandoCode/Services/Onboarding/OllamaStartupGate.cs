using MandoCode.Models;

namespace MandoCode.Services;

/// <summary>
/// Decides whether startup connects to Ollama. Shared by all panes, so the question is asked
/// once per run even when several panes start together or are opened later.
/// </summary>
public sealed class OllamaStartupGate
{
    private readonly object _lock = new();
    private TaskCompletionSource<bool?>? _answer;

    /// <param name="mode">The saved <see cref="MandoCodeConfig.OllamaStartup"/> value.</param>
    /// <param name="hasAcpAgents">Whether any ACP agent is configured. Without one, every agent needs Ollama,
    /// so startup connects without asking unless "when needed" was set explicitly.</param>
    /// <param name="ask">Asks the user; null when the asking pane closed before an answer.</param>
    /// <returns>True to connect now; false to connect when needed; null if nobody answered.</returns>
    public async Task<bool?> ResolveAsync(string? mode, bool hasAcpAgents, Func<Task<bool?>> ask)
    {
        if (mode == MandoCodeConfig.OllamaStartupWhenNeeded) return false;
        if (mode == MandoCodeConfig.OllamaStartupAlways || !hasAcpAgents) return true;

        while (true)
        {
            TaskCompletionSource<bool?> source;
            bool owner;
            lock (_lock)
            {
                owner = _answer is null;
                source = _answer ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            if (!owner)
            {
                // A null answer means the asking pane closed; the next waiting pane asks instead.
                if (await source.Task is { } shared) return shared;
                continue;
            }

            bool? answer = null;
            try { answer = await ask(); }
            finally
            {
                if (answer is null) lock (_lock) _answer = null;
                source.SetResult(answer);
            }
            return answer;
        }
    }
}
