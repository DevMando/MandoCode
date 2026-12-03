using System.Diagnostics;
using System.Text;
using System.Text.Json;

internal static class TerminalFixture
{
    public static (string Command, string[] Args) Invocation(string mode)
    {
        var host = Environment.ProcessPath!;
        var prefix = string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase)
            ? new[] { typeof(TerminalFixture).Assembly.Location } : Array.Empty<string>();
        return (host, [.. prefix, "--terminal-fixture", mode]);
    }
    public static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        switch (args.ElementAtOrDefault(1))
        {
            case "inspect":
                Console.Write(JsonSerializer.Serialize(new { Cwd = Environment.CurrentDirectory, Args = args.Skip(2).ToArray(), Value = Environment.GetEnvironmentVariable("TERM_TEST") }));
                return 7;
            case "mixed": Console.Write("standard output"); Console.Error.Write("standard error"); return 7;
            case "flood": Console.Write(new string('X', 4 * 1024 * 1024) + "END"); return 0;
            case "unicode": Console.Write(string.Concat(Enumerable.Repeat("🙂é", 2048)) + "END"); return 0;
            case "child":
                var invocation = Invocation("wait");
                var info = new ProcessStartInfo(invocation.Command) { UseShellExecute = false };
                foreach (var arg in invocation.Args) info.ArgumentList.Add(arg);
                using (var child = Process.Start(info)!)
                {
                    Console.WriteLine("child:" + child.Id);
                    await Task.Delay(Timeout.InfiniteTimeSpan);
                }
                return 0;
            default: Console.Write("ready"); Console.Out.Flush(); await Task.Delay(Timeout.InfiniteTimeSpan); return 0;
        }
    }
}
