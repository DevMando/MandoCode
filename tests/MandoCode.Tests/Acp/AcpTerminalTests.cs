using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MandoCode.Acp;
using MandoCode.Acp.Protocol;
using MandoCode.Acp.Transport;
using MandoCode.Models;
using MandoCode.Services;
using MandoCode.Services.Acp;
using Spectre.Console.Rendering;
using Xunit;

namespace MandoCode.Tests.Acp;

[Collection("AcpProcesses")]
public sealed class AcpTerminalTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mandocode-terminals-" + Guid.NewGuid().ToString("N"));
    private readonly string _host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? AcpCommandResolver.Resolve("dotnet", []).ExecutablePath;
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "MandoCode.Acp.MockAgent.dll");
    public AcpTerminalTests() => Directory.CreateDirectory(_root);
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
    private string Start(AgentTerminalManager manager, string mode, CancellationToken cancellation = default, ulong? limit = null, params string[] extra) =>
        manager.Create("session", _host, [Fixture, "--terminal-fixture", mode, .. extra], _root,
            new Dictionary<string, string> { ["TERM_TEST"] = "a value with spaces" }, limit, cancellation);
    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }

    [Fact]
    public async Task RunsLiteralArgumentsAndEnvironmentInTheRequestedDirectoryAndReportsExit()
    {
        await using var manager = new AgentTerminalManager(new Dictionary<string, string>());
        var id = Start(manager, "inspect", extra: ["argument with spaces; $(not-executed)"]);
        var result = await manager.WaitAsync("session", id, CancellationToken.None).Within(15);
        Assert.Equal(7, result.ExitCode);
        Assert.True(result.Finished);
        using var json = JsonDocument.Parse(result.Output);
        Assert.True(AcpPaths.SameFolder(_root, json.RootElement.GetProperty("Cwd").GetString()!));
        Assert.Equal("argument with spaces; $(not-executed)", json.RootElement.GetProperty("Args")[0].GetString());
        Assert.Equal("a value with spaces", json.RootElement.GetProperty("Value").GetString());
        Assert.Throws<KeyNotFoundException>(() => manager.Output("another-session", id));
        await manager.ReleaseAsync("session", id, CancellationToken.None);
        Assert.Throws<KeyNotFoundException>(() => manager.Output("session", id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(10000)]
    public async Task OutputLimitRetainsTheTailWithoutSplittingUtf8Characters(int limit)
    {
        await using var manager = new AgentTerminalManager(new Dictionary<string, string>());
        var id = Start(manager, "unicode", limit: (ulong)limit);
        var result = await manager.WaitAsync("session", id, CancellationToken.None).Within(15);
        Assert.True(result.Truncated);
        Assert.True(Encoding.UTF8.GetByteCount(result.Output) <= limit);
        Assert.DoesNotContain("\uFFFD", result.Output);
        if (limit == 9) Assert.Equal("🙂éEND", result.Output);
        if (limit == 0) Assert.Empty(result.Output);
    }

    [Fact]
    public async Task LargeOutputIsDrainedWhileRetainingOnlyTheConfiguredTail()
    {
        await using var manager = new AgentTerminalManager(new Dictionary<string, string>());
        var id = Start(manager, "flood", limit: ulong.MaxValue);
        var result = await manager.WaitAsync("session", id, CancellationToken.None).Within(15);
        Assert.True(result.Truncated);
        Assert.Equal(AgentTerminalManager.MaxOutputBytes, Encoding.UTF8.GetByteCount(result.Output));
        Assert.EndsWith("END", result.Output);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task LiveOutputDoesNotRequireANewlineAndKillKeepsOutputUntilRelease()
    {
        var changes = new ConcurrentQueue<AgentTerminalSnapshot>();
        await using var manager = new AgentTerminalManager(new Dictionary<string, string>(), changes.Enqueue);
        var id = Start(manager, "wait");
        await Until(() => manager.Output("session", id).Output.Contains("ready"));
        Assert.False(manager.Output("session", id).Finished);
        await manager.KillAsync("session", id, CancellationToken.None).Within(10);
        var result = manager.Output("session", id);
        Assert.True(result.Finished);
        Assert.Contains("ready", result.Output);
        await manager.ReleaseAsync("session", id, CancellationToken.None);
        Assert.Contains(changes, change => change.Id == id && change.Released && change.Output.Contains("ready"));
    }

    [Fact]
    public async Task TurnCancellationKillsTheCommandAndItsChildProcess()
    {
        await using var manager = new AgentTerminalManager(new Dictionary<string, string>());
        using var cancellation = new CancellationTokenSource();
        var id = Start(manager, "child", cancellation.Token);
        await Until(() => manager.Output("session", id).Output.Contains("child:"));
        var child = int.Parse(Regex.Match(manager.Output("session", id).Output, @"child:(\d+)").Groups[1].Value);
        cancellation.Cancel();
        var result = await manager.WaitAsync("session", id, CancellationToken.None).Within(10);
        Assert.Equal("Cancelled", result.StopReason);
        await Until(() => !Alive(child));
    }
    private static bool Alive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return false;
            if (OperatingSystem.IsLinux() && File.Exists($"/proc/{pid}/stat") && File.ReadAllText($"/proc/{pid}/stat").Contains(") Z ")) return false;
            return true;
        }
        catch (ArgumentException) { return false; }
    }

    [Fact]
    public async Task CancellingOnlyAWaitDoesNotKillTheCommand()
    {
        await using var manager = new AgentTerminalManager(new Dictionary<string, string>());
        var id = Start(manager, "wait");
        using var cancellation = new CancellationTokenSource();
        var waiting = manager.WaitAsync("session", id, cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.False(manager.Output("session", id).Finished);
        await manager.KillAsync("session", id, CancellationToken.None).Within(10);
    }

    [Fact]
    public async Task DurationLimitAndDisposalStopOwnedCommands()
    {
        await using var timed = new AgentTerminalManager(new Dictionary<string, string>(), maxDuration: TimeSpan.FromMilliseconds(200));
        var id = Start(timed, "wait");
        Assert.Equal("Time limit reached", (await timed.WaitAsync("session", id, CancellationToken.None).Within(10)).StopReason);
        var changes = new ConcurrentQueue<AgentTerminalSnapshot>();
        var manager = new AgentTerminalManager(new Dictionary<string, string>(), changes.Enqueue);
        var active = Start(manager, "wait");
        await manager.DisposeAsync();
        Assert.Contains(changes, snapshot => snapshot.Id == active && snapshot.Finished);
        Assert.Throws<ObjectDisposedException>(() => Start(manager, "wait"));
        await manager.DisposeAsync();
    }

    [Fact]
    public async Task WorkingDirectoryMustExistInsideTheProjectAndCannotEscapeViaLinks()
    {
        var outside = Path.Combine(_root, "..", "outside-terminal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            await using var handler = new AcpTerminalHandler(_root, new());
            CreateTerminalRequest Request(string cwd) => new() { SessionId = "s", Command = _host, Args = [Fixture, "--terminal-fixture", "mixed"], Cwd = cwd };
            await Assert.ThrowsAsync<JsonRpcException>(() => handler.CreateAsync(Request(outside), CancellationToken.None).AsTask());
            await Assert.ThrowsAsync<JsonRpcException>(() => handler.CreateAsync(Request("relative"), CancellationToken.None).AsTask());
            await Assert.ThrowsAsync<JsonRpcException>(() => handler.CreateAsync(Request(Path.Combine(_root, "missing")), CancellationToken.None).AsTask());
            var link = Path.Combine(_root, "link");
            if (Links.TryDirectoryLink(link, outside))
            {
                try { await Assert.ThrowsAsync<JsonRpcException>(() => handler.CreateAsync(Request(link), CancellationToken.None).AsTask()); }
                finally { Directory.Delete(link); }
            }
        }
        finally { Directory.Delete(outside); }
    }

    [Fact]
    public void TerminalDetailsStayLiveAcrossTurnsAndRemainVisibleAfterRelease()
    {
        var calls = new ConcurrentDictionary<string, AcpToolActivity>();
        var store = new AcpToolActivityStore((activity, added) => calls[activity.Snapshot.Id] = activity);
        store.BeginTurn();
        store.Apply(new ToolCall { ToolCallId = "call", Title = "Run tests", Content = [new TerminalToolCallContent { TerminalId = "terminal" }] });
        var activity = calls["call"];
        Assert.True(activity.Snapshot.OutputUnavailable);
        var terminal = new AgentTerminalSnapshot("terminal", "s", "dotnet", "Running tests", false, false, null, null, false);
        store.TerminalChanged(terminal);
        Assert.False(activity.Snapshot.OutputUnavailable);
        Assert.Contains("Running tests", Plain.Of(activity));
        store.TrackHostTerminal("terminal", "dotnet");
        Assert.Equal("Running", calls["host-terminal-terminal"].Snapshot.Status);
        store.EndTurn("Unfinished");
        Assert.Equal("Running", calls["host-terminal-terminal"].Snapshot.Status);
        store.BeginTurn();
        store.TerminalChanged(terminal with { Output = "All tests passed", Finished = true, ExitCode = 0, Released = true });
        Assert.Contains("All tests passed", Plain.Of(activity));
        Assert.DoesNotContain("unavailable", Plain.Of(activity));
        Assert.Equal("Completed", calls["host-terminal-terminal"].Snapshot.Status);
    }

    [Fact]
    public async Task RealAcpAgentUsesAllFiveTerminalMethodsAndRendersFinalOutput()
    {
        var calls = new ConcurrentDictionary<string, AcpToolActivity>();
        var store = new AcpToolActivityStore((activity, added) => calls[activity.Snapshot.Id] = activity);
        var config = new AcpAgentConfig { Command = _host, Args = [Fixture, "terminal-roundtrip"] };
        var terminal = new AcpTerminalHandler(_root, config, store.TerminalChanged);
        var handler = new AcpClientHandler(null, new AcpFileSystemHandler(_root), terminal);
        Assert.True(handler.Capabilities.Terminal);
        await using var runtime = new AcpAgentRuntime("mock", config, _root, new AcpAgentLauncher(new InMemoryTrustStore()),
            _ => Task.FromResult(true), logDirectory: Path.Combine(_root, "logs"), handler: handler);
        await runtime.ConnectAsync(CancellationToken.None).Within(30);
        var result = await new AcpTurnDriver(new Sink(store)).RunAsync(runtime, [new TextContent(_root)], CancellationToken.None).Within(20);
        Assert.Null(result.Error);
        Assert.Contains("exit=7", result.ReplyText);
        Assert.Contains("standard output", result.ReplyText);
        Assert.Contains("standard error", result.ReplyText);
        Assert.Contains("released=True", result.ReplyText);
        var activity = calls["terminal-call"];
        Assert.False(activity.Snapshot.OutputUnavailable);
        Assert.Contains("standard output", Plain.Of(activity));
        Assert.Contains("standard error", Plain.Of(activity));
        Assert.True(Assert.Single(activity.Snapshot.Terminals).Released);
    }
    [Theory]
    [InlineData("clear")]
    [InlineData("dispose")]
    [InlineData("crash")]
    public async Task RuntimeLifecycleCleansUpSessionTerminals(string action)
    {
        var changes = new ConcurrentQueue<AgentTerminalSnapshot>();
        var config = new AcpAgentConfig { Command = _host, Args = [Fixture, action == "crash" ? "terminal-crash" : "terminal-background"] };
        var handler = new AcpClientHandler(null, null, new AcpTerminalHandler(_root, config, changes.Enqueue));
        await using var runtime = new AcpAgentRuntime("mock", config, _root, new AcpAgentLauncher(new InMemoryTrustStore()),
            _ => Task.FromResult(true), logDirectory: Path.Combine(_root, "logs"), handler: handler);
        await runtime.ConnectAsync(CancellationToken.None).Within(30);
        var result = await new AcpTurnDriver(new Sink(new AcpToolActivityStore((_, _) => { })))
            .RunAsync(runtime, [new TextContent(_root)], CancellationToken.None).Within(20);
        await Until(() => !changes.IsEmpty);
        var initial = changes.First();
        if (action == "clear")
        {
            await runtime.NewConversationAsync(CancellationToken.None).Within(15);
            await Assert.ThrowsAsync<JsonRpcException>(() => handler.TerminalOutputAsync(new() { SessionId = initial.SessionId, TerminalId = initial.Id }, CancellationToken.None).AsTask());
        }
        if (action == "dispose") await runtime.DisposeAsync();
        if (action == "crash") Assert.NotNull(result.Error);
        await Until(() => changes.Any(c => c.Id == initial.Id && c.Finished));
    }

    [Fact]
    public async Task CancellingAnAcpTurnStopsItsHostCommandWithoutStoppingOtherPanes()
    {
        var changes = new ConcurrentQueue<AgentTerminalSnapshot>();
        var config = new AcpAgentConfig { Command = _host, Args = [Fixture, "terminal-cancel"] };
        var handler = new AcpClientHandler(null, null, new AcpTerminalHandler(_root, config, changes.Enqueue));
        await using var runtime = new AcpAgentRuntime("mock", config, _root, new AcpAgentLauncher(new InMemoryTrustStore()),
            _ => Task.FromResult(true), logDirectory: Path.Combine(_root, "logs"), handler: handler);
        await using var other = new AgentTerminalManager(new Dictionary<string, string>());
        var otherId = Start(other, "wait");
        await runtime.ConnectAsync(CancellationToken.None).Within(30);
        using var cancellation = new CancellationTokenSource();
        var run = new AcpTurnDriver(new Sink(new AcpToolActivityStore((_, _) => { })))
            .RunAsync(runtime, [new TextContent(_root)], cancellation.Token);
        await Until(() => changes.Any(c => !c.Finished));
        cancellation.Cancel();
        var outcome = await run.Within(15);
        Assert.True(outcome.Cancelled);
        await Until(() => changes.Any(c => c.Finished));
        Assert.False(other.Output("session", otherId).Finished);
        Assert.Equal(AcpRuntimeStatus.Ready, runtime.Status);
    }

    private sealed class Sink(AcpToolActivityStore store) : IAcpTurnSink
    {
        public void Preview(string? tail) { }
        public void Activity(string label) { }
        public void Reply(string markdown) { }
        public void Block(IRenderable block) { }
        public void Notice(string text) { }
        public void Error(string text) { }
        public void BeginToolActivities() => store.BeginTurn();
        public bool ToolCall(ToolCallBase call) { store.Apply(call); return true; }
        public void EndToolActivities(string status) => store.EndTurn(status);
    }
}
