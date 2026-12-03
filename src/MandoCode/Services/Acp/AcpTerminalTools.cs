using System.ComponentModel;
using MandoCode.Acp.Protocol;
using Microsoft.Extensions.AI;

namespace MandoCode.Services.Acp;

/// <summary>The same session-owned terminal backend, accessible to adapters through the host MCP bridge.</summary>
public sealed class AcpTerminalTools(AcpTerminalHandler handler, Func<string?> session,
    Func<CancellationToken>? commandLifetime = null)
{
    public IEnumerable<AIFunction> Functions =>
    [
        AIFunctionFactory.Create(Create, new() { Name = "create_terminal" }),
        AIFunctionFactory.Create(Output, new() { Name = "get_terminal_output" }),
        AIFunctionFactory.Create(Wait, new() { Name = "wait_for_terminal" }),
        AIFunctionFactory.Create(Kill, new() { Name = "kill_terminal" }),
        AIFunctionFactory.Create(Release, new() { Name = "release_terminal" })
    ];
    private string Owner => session() ?? throw new InvalidOperationException("This ACP session is not ready.");

    [Description("Runs a non-interactive command in a MandoCode-managed terminal for this ACP session. Pass the executable and literal arguments separately; use an explicit shell executable for shell syntax. The working directory defaults to this agent's project and must stay inside it. Returns a terminalId immediately; use get_terminal_output or wait_for_terminal, and release_terminal when finished. Commands have a ten-minute limit and bounded UTF-8 output. Run only work the user requested, following the agent's approval mode.")]
    public async Task<CreateTerminalResponse> Create(string command, string[]? args = null, string? cwd = null,
        Dictionary<string, string>? env = null, ulong? outputByteLimit = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = Owner;
        var result = await handler.CreateAsync(new CreateTerminalRequest
        {
            SessionId = owner, Command = command, Args = args ?? [], Cwd = cwd, OutputByteLimit = outputByteLimit,
            Env = (env ?? []).Select(pair => new EnvVariable { Name = pair.Key, Value = pair.Value }).ToArray()
        }, commandLifetime?.Invoke() ?? cancellationToken);
        handler.ShowInTranscript(owner, result.TerminalId);
        return result;
    }
    [Description("Reads a MandoCode terminal's current output, truncation flag, and exit status if it has finished. Does not start or stop a command. Terminal IDs belong only to this agent's current ACP session.")]
    public ValueTask<TerminalOutputResponse> Output(string terminalId, CancellationToken cancellationToken = default) =>
        handler.OutputAsync(new() { SessionId = Owner, TerminalId = terminalId }, cancellationToken);

    [Description("Waits up to timeoutSeconds (default 30, maximum 120) for a MandoCode terminal to finish, then returns its current output and exit status. A timeout does not stop the command. Avoid repeated polling when the result is not needed yet.")]
    public async Task<TerminalOutputResponse> Wait(string terminalId, int timeoutSeconds = 30, CancellationToken cancellationToken = default)
    {
        var owner = Owner;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 120)));
        try { await handler.WaitAsync(new() { SessionId = owner, TerminalId = terminalId }, timeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        return await handler.OutputAsync(new() { SessionId = owner, TerminalId = terminalId }, cancellationToken);
    }
    [Description("Stops a command and its process tree in this ACP session. Its captured output remains readable until release_terminal.")]
    public async Task<string> Kill(string terminalId, CancellationToken cancellationToken = default)
    {
        await handler.KillAsync(new() { SessionId = Owner, TerminalId = terminalId }, cancellationToken);
        return "Command stopped. Its output is retained until the terminal is released.";
    }
    [Description("Releases a MandoCode terminal when no longer needed, stopping its command if still running. The ID becomes invalid; previously displayed output remains in the conversation.")]
    public async Task<string> Release(string terminalId, CancellationToken cancellationToken = default)
    {
        await handler.ReleaseAsync(new() { SessionId = Owner, TerminalId = terminalId }, cancellationToken);
        return "Terminal released.";
    }
}
