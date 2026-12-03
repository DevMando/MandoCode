using System.ComponentModel;
using MandoCode.Acp;
using MandoCode.Acp.Protocol;
using MandoCode.Acp.Transport;
using MandoCode.Models;

namespace MandoCode.Services.Acp;

public sealed class AcpTerminalHandler : IAsyncDisposable
{
    private readonly AcpFileSystemHandler _paths;
    private readonly string _root;
    private readonly AgentTerminalManager _manager;
    private readonly Action<string, string>? _show;
    public AcpTerminalHandler(string root, AcpAgentConfig config, Action<AgentTerminalSnapshot>? changed = null, Action<string, string>? show = null)
    {
        _show = show;
        _root = Path.GetFullPath(root);
        _paths = new(root);
        var environment = AcpEnvironment.Build(AcpEnvironment.CaptureCurrent(),
            new AcpLaunchSpec("terminal", "", [], config.Env, config.PassAnthropicApiKey, root), OperatingSystem.IsWindows());
        _manager = new(environment, changed);
    }
    public ValueTask<CreateTerminalResponse> CreateAsync(CreateTerminalRequest request, CancellationToken turn)
    {
        try
        {
            var cwd = _paths.GuardDirectory(request.Cwd ?? _root);
            var env = request.Env.ToDictionary(e => e.Name, e => e.Value, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            return ValueTask.FromResult(new CreateTerminalResponse { TerminalId = _manager.Create(request.SessionId, request.Command,
                request.Args, cwd, env, request.OutputByteLimit, turn) });
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or Win32Exception or InvalidOperationException)
        { throw new JsonRpcException(AcpErrorCodes.InvalidParams, "Could not start terminal: " + ex.Message); }
    }
    public ValueTask<TerminalOutputResponse> OutputAsync(TerminalOutputRequest request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var snapshot = Get(request.SessionId, request.TerminalId);
        return ValueTask.FromResult(new TerminalOutputResponse { Output = snapshot.Output, Truncated = snapshot.Truncated,
            ExitStatus = snapshot.Finished ? Exit(snapshot) : null });
    }
    public async ValueTask<WaitForTerminalExitResponse> WaitAsync(WaitForTerminalExitRequest request, CancellationToken cancellation)
    {
        Get(request.SessionId, request.TerminalId);
        var snapshot = await _manager.WaitAsync(request.SessionId, request.TerminalId, cancellation);
        var status = Exit(snapshot);
        return new() { ExitCode = status.ExitCode, Signal = status.Signal };
    }
    public async ValueTask<KillTerminalCommandResponse> KillAsync(KillTerminalCommandRequest request, CancellationToken cancellation)
    {
        Get(request.SessionId, request.TerminalId);
        await _manager.KillAsync(request.SessionId, request.TerminalId, cancellation);
        return new();
    }
    public async ValueTask<ReleaseTerminalResponse> ReleaseAsync(ReleaseTerminalRequest request, CancellationToken cancellation)
    {
        Get(request.SessionId, request.TerminalId);
        await _manager.ReleaseAsync(request.SessionId, request.TerminalId, cancellation);
        return new();
    }
    private AgentTerminalSnapshot Get(string sessionId, string id)
    {
        try { return _manager.Output(sessionId, id); }
        catch (KeyNotFoundException ex) { throw new JsonRpcException(AcpErrorCodes.ResourceNotFound, ex.Message); }
    }
    private static TerminalExitStatus Exit(AgentTerminalSnapshot snapshot) => new()
    { ExitCode = snapshot.ExitCode is { } code ? unchecked((uint)code) : null, Signal = snapshot.ExitCode is null && snapshot.StopReason is not null ? "SIGTERM" : null };
    public void ShowInTranscript(string owner, string id) => _show?.Invoke(id, Get(owner, id).Command);
    public Task StopSessionAsync(string id, bool release) => _manager.StopSessionAsync(id, release);
    public ValueTask DisposeAsync() => _manager.DisposeAsync();
}
