using MandoCode.Acp;
using MandoCode.Acp.Client;
using MandoCode.Acp.Protocol;

namespace MandoCode.Services.Acp;

/// <summary>
/// What the agent may call back into: permission questions, file access, and optional host command terminals. A capability is advertised only when its
/// handler is connected, so an agent is never offered something that would be refused.
/// </summary>
public sealed class AcpClientHandler : IAcpClientHandler, IAsyncDisposable
{
    private readonly AcpPermissionPrompter? _permissions;
    private readonly AcpFileSystemHandler? _files;

    public AcpClientHandler(AcpPermissionPrompter? permissions, AcpFileSystemHandler? files, AcpTerminalHandler? terminals = null)
    {
        _permissions = permissions;
        _files = files;
        Terminals = terminals;
    }

    public AcpTerminalHandler? Terminals { get; }

    public ClientCapabilities Capabilities => new()
    {
        Terminal = Terminals is not null,
        Fs = new FileSystemCapabilities { ReadTextFile = _files is not null, WriteTextFile = _files is not null },
    };

    public ValueTask<RequestPermissionResponse> RequestPermissionAsync(RequestPermissionRequest request, CancellationToken cancellationToken) =>
        _permissions is null
            ? ValueTask.FromResult(new RequestPermissionResponse { Outcome = new CancelledPermissionOutcome() })
            : _permissions.RequestAsync(request, cancellationToken);

    public ValueTask<ReadTextFileResponse> ReadTextFileAsync(ReadTextFileRequest request, CancellationToken cancellationToken) =>
        _files is null
            ? throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "fs/read_text_file is not supported.")
            : ValueTask.FromResult(_files.Read(request));

    public ValueTask<WriteTextFileResponse> WriteTextFileAsync(WriteTextFileRequest request, CancellationToken cancellationToken) =>
        _files is null
            ? throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "fs/write_text_file is not supported.")
            : ValueTask.FromResult(_files.Write(request));
    public ValueTask<CreateTerminalResponse> CreateTerminalAsync(CreateTerminalRequest request, CancellationToken cancellationToken) =>
        Terminals is { } terminal ? terminal.CreateAsync(request, cancellationToken)
            : throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "Terminal support is not enabled.");

    public ValueTask<TerminalOutputResponse> TerminalOutputAsync(TerminalOutputRequest request, CancellationToken cancellationToken) =>
        Terminals is { } terminal ? terminal.OutputAsync(request, cancellationToken)
            : throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "Terminal support is not enabled.");

    public ValueTask<WaitForTerminalExitResponse> WaitForTerminalExitAsync(WaitForTerminalExitRequest request, CancellationToken cancellationToken) =>
        Terminals is { } terminal ? terminal.WaitAsync(request, cancellationToken)
            : throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "Terminal support is not enabled.");

    public ValueTask<KillTerminalCommandResponse> KillTerminalAsync(KillTerminalCommandRequest request, CancellationToken cancellationToken) =>
        Terminals is { } terminal ? terminal.KillAsync(request, cancellationToken)
            : throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "Terminal support is not enabled.");

    public ValueTask<ReleaseTerminalResponse> ReleaseTerminalAsync(ReleaseTerminalRequest request, CancellationToken cancellationToken) =>
        Terminals is { } terminal ? terminal.ReleaseAsync(request, cancellationToken)
            : throw new JsonRpcException(AcpErrorCodes.MethodNotFound, "Terminal support is not enabled.");

    public ValueTask DisposeAsync() => Terminals?.DisposeAsync() ?? ValueTask.CompletedTask;

}
