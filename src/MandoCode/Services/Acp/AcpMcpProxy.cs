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
        try
        {
            using var cancellation = new CancellationTokenSource();
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(10000, cancellation.Token);
            using (var auth = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                await pipe.WriteAsync(Encoding.ASCII.GetBytes(token), auth.Token);
                await pipe.FlushAsync(auth.Token);
                var ack = new byte[1];
                await pipe.ReadExactlyAsync(ack, auth.Token);
                if (ack[0] != 1) return 1;
            }
            var input = Console.OpenStandardInput().CopyToAsync(pipe, cancellation.Token);
            var output = pipe.CopyToAsync(Console.OpenStandardOutput(), cancellation.Token);
            var completed = await Task.WhenAny(input, output);
            await completed;
            await cancellation.CancelAsync();
            // A redirected console read may not support cancellation. Process exit closes it.
            return 0;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync("The MandoCode MCP connection is no longer available. Restart this ACP agent to reconnect.");
            return 1;
        }
    }
}
