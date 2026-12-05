using System.IO.Pipes;
using System.Text;

namespace MandoCode.Services.Acp;

/// <summary>Protocol-only stdio transport for an ACP adapter's MCP subprocess.</summary>
public static class AcpMcpProxy
{
    public static async Task<int> RunAsync()
    {
        var name = Environment.GetEnvironmentVariable(AcpMcpBridge.PipeVariable);
        var token = Environment.GetEnvironmentVariable(AcpMcpBridge.TokenVariable);
        if (name is null || !name.StartsWith("mandocode-acp-", StringComparison.Ordinal) || token?.Length != 64)
        {
            await Console.Error.WriteLineAsync("This MCP endpoint must be started by an active MandoCode ACP pane.");
            return 1;
        }
        var stage = "connecting to the host pipe";
        try
        {
            using var cancellation = new CancellationTokenSource();
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(10000, cancellation.Token).ConfigureAwait(false);
            stage = "authenticating with the host";
            using (var auth = new CancellationTokenSource(AcpMcpBridge.AuthenticationTimeout))
            {
                await pipe.WriteAsync(Encoding.ASCII.GetBytes(token), auth.Token).ConfigureAwait(false);
                await pipe.FlushAsync(auth.Token).ConfigureAwait(false);
                var ack = new byte[1];
                await pipe.ReadExactlyAsync(ack, auth.Token).ConfigureAwait(false);
                if (ack[0] != 1) throw new UnauthorizedAccessException();
            }
            stage = "relaying MCP messages";
            var input = Console.OpenStandardInput().CopyToAsync(pipe, cancellation.Token);
            var output = pipe.CopyToAsync(Console.OpenStandardOutput(), cancellation.Token);
            var completed = await Task.WhenAny(input, output).ConfigureAwait(false);
            await completed.ConfigureAwait(false);
            await cancellation.CancelAsync().ConfigureAwait(false);
            // A redirected console read may not support cancellation. Process exit closes it.
            return 0;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            // Do not include exception messages, pipe names, or credentials in diagnostics.
            await Console.Error.WriteLineAsync($"The MandoCode MCP connection failed while {stage} ({ex.GetType().Name}). Restart this ACP agent to reconnect.").ConfigureAwait(false);
            return 1;
        }
    }
}
