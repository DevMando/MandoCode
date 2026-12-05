using System.IO.Pipes;
using System.Text;
using MandoCode.Services;
using MandoCode.Services.Acp;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace MandoCode.Tests.Acp;

[Collection("TUI console routing")]
public class AcpMcpBridgeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RealProxyAllowsDelayedAuthenticationAndReportsClosedHandshakeWithoutSecrets(bool acknowledge)
    {
        await using var services = AcpTestHost.Services();
        var pane = services.GetRequiredService<AgentWorkspace>().Add(acpAgent: "codex");
        await using var bridge = new AcpMcpBridge(pane, services.GetRequiredService<CliDelegations>(), new SnapshotStore(null));
        var name = "mandocode-acp-" + Guid.NewGuid().ToString("N");
        await using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var start = new System.Diagnostics.ProcessStartInfo(bridge.Descriptor.Command)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in bridge.Descriptor.Args) start.ArgumentList.Add(arg);
        foreach (var env in bridge.Descriptor.Env) start.Environment[env.Name] = env.Value;
        start.Environment[AcpMcpBridge.PipeVariable] = name;
        using var process = System.Diagnostics.Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        try
        {
            await pipe.WaitForConnectionAsync(timeout.Token);
            await pipe.ReadExactlyAsync(new byte[64], timeout.Token);
            if (acknowledge)
            {
                // Exceed the previous five-second handshake deadline with a real helper process.
                await Task.Delay(TimeSpan.FromSeconds(6), timeout.Token);
                await pipe.WriteAsync(new byte[] { 1 }, timeout.Token);
                await pipe.FlushAsync(timeout.Token);
            }
            await pipe.DisposeAsync();
            await process.WaitForExitAsync(timeout.Token);
            var stderr = await errors;
            Assert.Empty(await output); // Protocol stdout stays clean.
            Assert.Equal(acknowledge ? 0 : 1, process.ExitCode);
            if (acknowledge) Assert.Empty(stderr);
            else
            {
                Assert.Contains("authenticating with the host", stderr);
                Assert.Contains("EndOfStreamException", stderr);
                Assert.DoesNotContain(name, stderr);
                Assert.DoesNotContain(start.Environment[AcpMcpBridge.TokenVariable]!, stderr);
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }

    [Fact]
    public async Task PipeHandshakeDoesNotWaitForTheCreatingSynchronizationContext()
    {
        await using var services = AcpTestHost.Services();
        var pane = services.GetRequiredService<AgentWorkspace>().Add(acpAgent: "codex");
        var context = new PausedContext();
        var previous = SynchronizationContext.Current;
        AcpMcpBridge bridge;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            bridge = new AcpMcpBridge(pane, services.GetRequiredService<CliDelegations>(), new SnapshotStore(null));
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        try
        {
            var env = bridge.Descriptor.Env.ToDictionary(e => e.Name, e => e.Value);
            await using var pipe = new NamedPipeClientStream(".", env["MANDOCODE_ACP_MCP_PIPE"], PipeDirection.InOut, PipeOptions.Asynchronous);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await pipe.ConnectAsync(timeout.Token);
            await pipe.WriteAsync(Encoding.ASCII.GetBytes(env["MANDOCODE_ACP_MCP_TOKEN"]), timeout.Token);
            var ack = new byte[1];
            await pipe.ReadExactlyAsync(ack, timeout.Token);
            Assert.Equal(1, ack[0]);
        }
        finally
        {
            context.Release();
            await bridge.DisposeAsync();
        }
    }

    private sealed class PausedContext : SynchronizationContext
    {
        private readonly object _gate = new();
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _pending = new();
        private bool _released;
        public override void Post(SendOrPostCallback callback, object? state)
        {
            lock (_gate)
            {
                if (!_released) { _pending.Enqueue((callback, state)); return; }
            }
            ThreadPool.QueueUserWorkItem(_ => callback(state));
        }
        public void Release()
        {
            lock (_gate)
            {
                _released = true;
                while (_pending.TryDequeue(out var item))
                {
                    var queued = item;
                    ThreadPool.QueueUserWorkItem(_ => queued.Callback(queued.State));
                }
            }
        }
    }

    private static StdioClientTransport Transport(AcpMcpBridge bridge) => new(new StdioClientTransportOptions
    {
        Name = "bridge-test", Command = bridge.Descriptor.Command, Arguments = bridge.Descriptor.Args.ToArray(),
        EnvironmentVariables = bridge.Descriptor.Env.ToDictionary(e => e.Name, e => (string?)e.Value)
    });
    private static string Text(CallToolResult result) => string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    [Fact]
    public async Task RealStdioHelper_ExposesTools_OnlyDuringAnOwnedTurn_AndRevokesOnClose()
    {
        await using var services = AcpTestHost.Services(configure: s => s.AddSingleton(new SnapshotStore(null)));
        var workspace = services.GetRequiredService<AgentWorkspace>();
        var self = workspace.Add(acpAgent: "codex");
        var peer = workspace.Add();
        peer.Name = "Teammate";
        await using var bridge = new AcpMcpBridge(self, services.GetRequiredService<CliDelegations>(), services.GetRequiredService<SnapshotStore>());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await using var client = await McpClient.CreateAsync(Transport(bridge), cancellationToken: timeout.Token);
        var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
        Assert.Contains(tools, t => t.Name == "list_agents");
        Assert.Contains(tools, t => t.Name == "delegate_to_agent");
        Assert.Contains(tools, t => t.Name == "create_snapshot");
        var idle = await client.CallToolAsync("list_agents", cancellationToken: timeout.Token);
        Assert.True(idle.IsError);
        using (bridge.BeginTurn(timeout.Token))
        {
            var result = await client.CallToolAsync("list_agents", cancellationToken: timeout.Token);
            Assert.NotEqual(true, result.IsError);
            Assert.Contains("Teammate", Text(result));
            Assert.DoesNotContain("Agent codex", Text(result));
        }
        Assert.True((await client.CallToolAsync("list_agents", cancellationToken: timeout.Token)).IsError);
        await bridge.DisposeAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => client.ListToolsAsync(cancellationToken: timeout.Token).AsTask());
    }

    [Fact]
    public async Task Collaboration_UsesThePaneIdentityAndCallChain_AndSnapshotsUseItsProject()
    {
        await using var services = AcpTestHost.Services(configure: s => s.AddSingleton(new SnapshotStore(null)));
        var workspace = services.GetRequiredService<AgentWorkspace>();
        var self = workspace.Add(acpAgent: "codex");
        var peer = workspace.Add();
        peer.Name = "Peer";
        CliPeerRequest? received = null;
        peer.AskPeer = request => { received = request; return Task.FromResult(new CliPeerAnswer(true, "orange comet")); };
        var store = services.GetRequiredService<SnapshotStore>();
        await using var bridge = new AcpMcpBridge(self, services.GetRequiredService<CliDelegations>(), store);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await using var client = await McpClient.CreateAsync(Transport(bridge), cancellationToken: timeout.Token);
        using (CliAgentCallChain.Enter(self.PersistKey))
        using (bridge.BeginTurn(timeout.Token))
        {
            var reply = await client.CallToolAsync("ask_agent_and_wait", new Dictionary<string, object?> { ["name"] = "Peer", ["question"] = "What is the phrase?" }, cancellationToken: timeout.Token);
            Assert.Contains("orange comet", Text(reply));
            Assert.NotNull(received);
            Assert.Equal(self.Name, received.From);
            Assert.Equal(new[] { self.PersistKey }, received.Chain);
            var saved = await client.CallToolAsync("create_snapshot", new Dictionary<string, object?> { ["name"] = "Progress", ["summary"] = "Remember orange comet." }, cancellationToken: timeout.Token);
            Assert.NotEqual(true, saved.IsError);
            var snapshot = Assert.Single(store.Items);
            Assert.Equal(self.Services.GetRequiredService<ProjectRootAccessor>().ProjectRoot, snapshot.ProjectRoot);
            var read = await client.CallToolAsync("read_snapshot", new Dictionary<string, object?> { ["id"] = snapshot.Id.ToString() }, cancellationToken: timeout.Token);
            Assert.Contains("Remember orange comet.", Text(read));
            var invalid = await client.CallToolAsync("create_snapshot", new Dictionary<string, object?> { ["name"] = "", ["summary"] = "x" }, cancellationToken: timeout.Token);
            Assert.True(invalid.IsError);
            Assert.Single(store.Items);
        }
        using (CliAgentCallChain.Enter(peer.PersistKey))
        using (CliAgentCallChain.Enter(self.PersistKey))
        using (bridge.BeginTurn(timeout.Token))
        {
            received = null;
            var rejected = await client.CallToolAsync("ask_agent_and_wait", new Dictionary<string, object?> { ["name"] = "Peer", ["question"] = "Loop?" }, cancellationToken: timeout.Token);
            Assert.Null(received);
            Assert.DoesNotContain("orange comet", Text(rejected));
        }
    }

    [Fact]
    public async Task EndingTheTurn_CancelsAnOutstandingPeerRequest_AndAllowsTheNextTurn()
    {
        await using var services = AcpTestHost.Services();
        var workspace = services.GetRequiredService<AgentWorkspace>();
        var self = workspace.Add(acpAgent: "codex");
        var peer = workspace.Add();
        peer.Name = "Peer";
        var received = new TaskCompletionSource<CliPeerRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.AskPeer = async request =>
        {
            received.TrySetResult(request);
            await Task.Delay(Timeout.InfiniteTimeSpan, request.Cancellation);
            return new CliPeerAnswer(false, "Cancelled");
        };
        await using var bridge = new AcpMcpBridge(self, services.GetRequiredService<CliDelegations>(), new SnapshotStore(null));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var client = await McpClient.CreateAsync(Transport(bridge), cancellationToken: timeout.Token);
        var turn = bridge.BeginTurn(timeout.Token);
        var pending = client.CallToolAsync("ask_agent_and_wait", new Dictionary<string, object?> { ["name"] = "Peer", ["question"] = "Wait" }, cancellationToken: timeout.Token);
        var request = await received.Task.WaitAsync(timeout.Token);
        turn.Dispose();
        Assert.True(request.Cancellation.IsCancellationRequested);
        Assert.True((await pending).IsError);
        using (bridge.BeginTurn(timeout.Token))
            Assert.NotEqual(true, (await client.CallToolAsync("list_agents", cancellationToken: timeout.Token)).IsError);
    }

    [Fact]
    public async Task SkillsThroughRealMcpHonorProjectOverridesDisabledFilesAndResourceBoundaries()
    {
        var work = Path.Combine(Path.GetTempPath(), "acp-shared-skills-" + Guid.NewGuid().ToString("N"));
        var user = Path.Combine(work, "user-skills");
        var project = Path.Combine(work, "project");
        void WriteSkill(string root, string folder, string body, bool disabled = false)
        {
            Directory.CreateDirectory(Path.Combine(root, folder));
            File.WriteAllText(Path.Combine(root, folder, disabled ? "SKILL.md.disabled" : "SKILL.md"), "---\nname: shared\ndescription: Shared workflow\n---\n" + body);
        }
        var projectSkills = Path.Combine(project, ".mandocode", "skills");
        WriteSkill(user, "shared", "User workflow");
        WriteSkill(projectSkills, "shared", "Project workflow. Read examples.txt.");
        WriteSkill(user, "disabled", "Disabled workflow", true);
        File.WriteAllText(Path.Combine(projectSkills, "shared", "examples.txt"), "Project helper text");
        try
        {
            await using var services = AcpTestHost.Services(project, s => s.AddScoped(_ => new MandoCode.Models.MandoCodeConfig
            { AllowPersistence = false, UserSkillsDirectory = user, ProjectSkillsDirectory = projectSkills }));
            var self = services.GetRequiredService<AgentWorkspace>().Add(acpAgent: "codex");
            await using var bridge = new AcpMcpBridge(self, services.GetRequiredService<CliDelegations>(), new SnapshotStore(null));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await using var client = await McpClient.CreateAsync(Transport(bridge), cancellationToken: timeout.Token);
            using (bridge.BeginTurn(timeout.Token))
            {
                var list = Text(await client.CallToolAsync("list_skills", cancellationToken: timeout.Token));
                Assert.Contains("shared", list);
                Assert.Contains("Project", list);
                Assert.DoesNotContain("disabled", list);
                var loaded = Text(await client.CallToolAsync("load_skill", new Dictionary<string, object?> { ["name"] = "shared" }, cancellationToken: timeout.Token));
                Assert.Contains("Project workflow", loaded);
                Assert.DoesNotContain("User workflow", loaded);
                var resource = await client.CallToolAsync("read_skill_resource", new Dictionary<string, object?> { ["name"] = "shared", ["path"] = "examples.txt" }, cancellationToken: timeout.Token);
                Assert.Contains("Project helper text", Text(resource));
                var escape = await client.CallToolAsync("read_skill_resource", new Dictionary<string, object?> { ["name"] = "shared", ["path"] = "../outside.txt" }, cancellationToken: timeout.Token);
                Assert.True(escape.IsError);
                File.Move(Path.Combine(projectSkills, "shared", "SKILL.md"), Path.Combine(projectSkills, "shared", "SKILL.md.disabled"));
                var fallback = Text(await client.CallToolAsync("load_skill", new Dictionary<string, object?> { ["name"] = "shared" }, cancellationToken: timeout.Token));
                Assert.Contains("User workflow", fallback);
                Assert.DoesNotContain("Project workflow", fallback);
            }
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }

    [Fact]
    public async Task HostTerminalToolsWorkThroughRealMcpAndRetainTheirDisplayedOutputAfterRelease()
    {
        await using var services = AcpTestHost.Services();
        var pane = services.GetRequiredService<AgentWorkspace>().Add(acpAgent: "codex");
        pane.Services.GetRequiredService<AcpRuntimeHolder>().Runtime = new FakeRuntime();
        var rows = new System.Collections.Concurrent.ConcurrentDictionary<string, AcpToolActivity>();
        var store = new AcpToolActivityStore((activity, added) => rows[activity.Snapshot.Id] = activity);
        store.BeginTurn();
        await using var terminal = new AcpTerminalHandler(Path.GetTempPath(), new(), store.TerminalChanged, store.TrackHostTerminal);
        using var lifetime = new CancellationTokenSource();
        await using var bridge = new AcpMcpBridge(pane, services.GetRequiredService<CliDelegations>(), new SnapshotStore(null), terminal, () => lifetime.Token);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await using var client = await McpClient.CreateAsync(Transport(bridge), cancellationToken: timeout.Token);
        var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
        Assert.Contains(tools, tool => tool.Name == "create_terminal");
        using (bridge.BeginTurn(timeout.Token))
        {
            var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? MandoCode.Acp.Transport.AcpCommandResolver.Resolve("dotnet", []).ExecutablePath;
            var created = await client.CallToolAsync("create_terminal", new Dictionary<string, object?>
            {
                ["command"] = host, ["args"] = new[] { Path.Combine(AppContext.BaseDirectory, "MandoCode.Acp.MockAgent.dll"), "--terminal-fixture", "mixed" }
            }, cancellationToken: timeout.Token);
            Assert.NotEqual(true, created.IsError);
            using var json = System.Text.Json.JsonDocument.Parse(Text(created));
            var id = json.RootElement.GetProperty("terminalId").GetString()!;
            var output = await client.CallToolAsync("wait_for_terminal", new Dictionary<string, object?> { ["terminalId"] = id }, cancellationToken: timeout.Token);
            Assert.Contains("standard output", Text(output));
            Assert.Contains("standard error", Text(output));
            var released = await client.CallToolAsync("release_terminal", new Dictionary<string, object?> { ["terminalId"] = id }, cancellationToken: timeout.Token);
            Assert.NotEqual(true, released.IsError);
            var row = rows["host-terminal-" + id];
            Assert.Contains("standard output", Plain.Of(row));
            Assert.True(Assert.Single(row.Snapshot.Terminals).Released);
            Assert.Equal("Failed", row.Snapshot.Status); // fixture exits with code 7
            Assert.True((await client.CallToolAsync("get_terminal_output", new Dictionary<string, object?> { ["terminalId"] = id }, cancellationToken: timeout.Token)).IsError);
        }
    }

    [Fact]
    public async Task WrongCredential_IsRejectedBeforeMcpInitialization()
    {
        await using var services = AcpTestHost.Services();
        var self = services.GetRequiredService<AgentWorkspace>().Add(acpAgent: "codex");
        await using var bridge = new AcpMcpBridge(self, services.GetRequiredService<CliDelegations>(), new SnapshotStore(null));
        var pipeName = bridge.Descriptor.Env.First(e => e.Name == "MANDOCODE_ACP_MCP_PIPE").Value;
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await pipe.ConnectAsync(timeout.Token);
        await pipe.WriteAsync(Encoding.ASCII.GetBytes(new string('0', 64)), timeout.Token);
        Assert.Equal(0, await pipe.ReadAsync(new byte[1], timeout.Token));
    }
}
