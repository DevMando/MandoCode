using System.Reflection;
using System.Text.Json;
using MandoCode.Acp.Protocol;
using MandoCode.Components;
using MandoCode.Models;
using MandoCode.Services;
using MandoCode.Services.Acp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MandoCode.Tests.Acp;

/// <summary>The real <see cref="App"/> component in an ACP pane with a fake agent runtime: /clear, /model, /compact, folder changes, --resume.</summary>
[Collection("TUI console routing")]
[Trait("Category", "Component")]
public class AcpPaneAppTests
{
    private static void SetField(App app, string name, object? value) =>
        typeof(App).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, value);

    private static T Field<T>(App app, string name) =>
        (T)typeof(App).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;

    private sealed class Harness : IAsyncDisposable
    {
        public ServiceProvider Services = default!;
        public AgentPane Pane = default!;
        public App App = default!;
        public FakeRuntime Runtime = new();
        public string Folder = default!;
        private IDisposable _scope = default!;

        public static Harness Create(Action<IServiceCollection>? configure = null)
        {
            var h = new Harness { Folder = Path.Combine(Path.GetTempPath(), "mandocode-acp-app-" + Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(h.Folder);
            h.Services = AcpTestHost.Services(h.Folder, configure);
            h.Pane = h.Services.GetRequiredService<AgentWorkspace>().Add(acpAgent: "claude");
            h.App = new App { Pane = h.Pane };
            foreach (var name in new[] { "ApprovalMenu", "PromptGate", "KeyCoordinator", "Config", "ProjectRoot", "Shell", "Spinner", "Lifetime" })
            {
                var property = typeof(App).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
                property.SetValue(h.App, h.Pane.Services.GetRequiredService(property.PropertyType));
            }

            h.Pane.Services.GetRequiredService<MandoCodeConfig>().AllowPersistence = true;   // --resume needs the remembered-session store
            SetField(h.App, "_acp", h.Runtime);
            h._scope = TuiConsole.Enter(h.Pane.Session, new StringWriter());
            return h;
        }

        public Task Run(string input) =>
            (Task)typeof(App).GetMethod("ExecuteSlashCommandAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(App, [input])!;

        public Task Shell(string line) =>
            (Task)typeof(App).GetMethod("RunShellLineAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(App, [line])!;

        public string Output => string.Join("\n", Pane.Session.Snapshot().Entries.Select(e => Plain.Of(e.Content)));
        public ApprovalSelectCoordinator Menu => Pane.Services.GetRequiredService<ApprovalSelectCoordinator>();
        public ProjectRootAccessor Root => Pane.Services.GetRequiredService<ProjectRootAccessor>();
        public List<ChatMsg> AcpMessages => Field<List<ChatMsg>>(App, "_acpMessages");
        public List<ChatMsg> NativeMessages => Field<List<ChatMsg>>(App, "_messages");

        public async Task AnswerMenuAsync(string answer)
        {
            for (var i = 0; i < 400 && !Menu.IsActive; i++)
                await Task.Delay(10);
            Assert.True(Menu.IsActive, "The question never appeared.");
            Menu.Submit(answer);
        }

        public async ValueTask DisposeAsync()
        {
            _scope.Dispose();
            await Services.DisposeAsync();
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }

    private static SessionConfigOption ModelOption(string current = "model-a") =>
        JsonSerializer.Deserialize($$"""
            {"id":"model","name":"Model","category":"model","type":"select","currentValue":"{{current}}",
             "options":[{"value":"model-a","name":"Model A"},{"value":"model-b","name":"Model B"}]}
            """, AcpJsonContext.Default.SessionConfigOption)!;

    // ─────────── /transcript-save ───────────

    [Fact]
    public async Task AgentModeCommandChangesTheAdvertisedSettingInTheSameSession()
    {
        await using var h = Harness.Create();
        h.Runtime.ConfigOptions = [JsonSerializer.Deserialize("""
            {"id":"mode","name":"Mode","category":"mode","type":"select","currentValue":"agent",
             "options":[{"value":"read-only","name":"Read-only"},{"value":"agent","name":"Auto review"}]}
            """, AcpJsonContext.Default.SessionConfigOption)!];
        await h.Run("/agent-acp-mode read-only");
        Assert.Equal(("mode", "read-only"), Assert.Single(h.Runtime.ConfigChanges));
        Assert.Equal(0, h.Runtime.NewConversations);
        Assert.Contains("Agent mode set", h.Output);
    }

    [Fact]
    public async Task AgentModeCommandIsRefusedDuringActiveWork()
    {
        await using var h = Harness.Create();
        SetField(h.App, "_requestCts", new CancellationTokenSource());
        await h.Run("/agent-acp-mode read-only");
        Assert.Empty(h.Runtime.ConfigChanges);
        Assert.Contains("current request to finish", h.Output);
    }

    [Fact]
    public async Task TranscriptSave_NamesTheAcpAgent_NotTheOllamaModel()
    {
        await using var h = Harness.Create();
        var ollamaModel = h.Pane.Services.GetRequiredService<MandoCodeConfig>().GetEffectiveModelName();
        var file = Path.Combine(h.Folder, "t.html");
        h.Pane.Session.AppendUserPrompt("hello from the ACP pane");

        await h.Run($"/transcript-save \"{file}\"");

        Assert.True(File.Exists(file), h.Output);
        var html = await File.ReadAllTextAsync(file);
        Assert.Contains("ACP · fake-adapter 1.2.3", html.Replace("&#183;", "·").Replace("&middot;", "·"));
        Assert.DoesNotContain(ollamaModel, html);
    }

    // ─────────── /clear ───────────

    [Fact]
    public async Task Clear_StartsANewSession_AndLeavesTheNativeConversationAlone()
    {
        await using var h = Harness.Create();
        h.Runtime.Support = new AcpSessionSupport(false, false, false, true);
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "old acp" });
        h.NativeMessages.Add(new ChatMsg { Role = "user", Text = "native" });

        await h.Run("/clear");

        Assert.Equal(1, h.Runtime.NewConversations);
        Assert.Empty(h.AcpMessages);
        Assert.Equal("native", Assert.Single(h.NativeMessages).Text);
        Assert.Contains("ACP conversation cleared", h.Output);
        Assert.Contains("native conversation of this pane was not touched", h.Output);
    }

    [Fact]
    public async Task Clear_WhileARequestRuns_IsRefusedWithAnExplanation()
    {
        await using var h = Harness.Create();
        SetField(h.App, "_requestCts", new CancellationTokenSource());
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "old acp" });

        await h.Run("/clear");

        Assert.Equal(0, h.Runtime.NewConversations);
        Assert.Single(h.AcpMessages);
        Assert.Contains("request is running", h.Output);
    }

    [Fact]
    public async Task Clear_WhenTheAgentIsNotRunning_SaysSo()
    {
        await using var h = Harness.Create();
        h.Runtime.Status = AcpRuntimeStatus.Failed;

        await h.Run("/clear");

        Assert.Equal(0, h.Runtime.NewConversations);
        Assert.Contains("not running", h.Output);
    }

    [Fact]
    public async Task Clear_WhenTheAgentRefusesANewSession_KeepsTheConversation()
    {
        await using var h = Harness.Create();
        h.Runtime.NewConversationFails = new InvalidOperationException("boom");
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "old acp" });

        await h.Run("/clear");

        Assert.Single(h.AcpMessages);
        Assert.Contains("boom", h.Output);
    }

    // ─────────── /model and /compact ───────────

    [Fact]
    public async Task Model_WithAValueArgument_SetsTheAgentsModelOption()
    {
        await using var h = Harness.Create();
        h.Runtime.ConfigOptions = [ModelOption()];

        await h.Run("/model model-b");

        Assert.Equal([("model", "model-b")], h.Runtime.ConfigChanges);
        Assert.Contains("Model set to Model B", h.Output);
    }

    [Fact]
    public async Task Model_WithoutAnArgument_AsksWhichOne_AndAppliesTheChoice()
    {
        await using var h = Harness.Create();
        h.Runtime.ConfigOptions = [ModelOption()];

        var run = h.Run("/model");
        await h.AnswerMenuAsync("Model B (model-b)");
        await run;

        Assert.Equal([("model", "model-b")], h.Runtime.ConfigChanges);
    }

    [Fact]
    public async Task Model_MenuStartsOnTheCurrentModel()
    {
        await using var h = Harness.Create();
        h.Runtime.ConfigOptions = [ModelOption(current: "model-b")];

        var run = h.Run("/model");
        for (var i = 0; i < 400 && !h.Menu.IsActive; i++)
            await Task.Delay(10);
        var start = h.Menu.InitialIndex;
        h.Menu.Submit(AcpPaneCommands.CancelLabel);
        await run;

        Assert.Equal(1, start);
    }

    [Fact]
    public async Task Model_CancelledInTheMenu_ChangesNothing()
    {
        await using var h = Harness.Create();
        h.Runtime.ConfigOptions = [ModelOption()];

        var run = h.Run("/model");
        await h.AnswerMenuAsync(AcpPaneCommands.CancelLabel);
        await run;

        Assert.Empty(h.Runtime.ConfigChanges);
    }

    [Fact]
    public async Task Model_WhenTheAgentOffersNoModelOption_SaysSo()
    {
        await using var h = Harness.Create();

        await h.Run("/model");

        Assert.Contains("does not expose a model setting", h.Output);
        Assert.Empty(h.Runtime.ConfigChanges);
    }

    [Fact]
    public async Task Model_WithAnUnknownValue_ListsTheAvailableOnes()
    {
        await using var h = Harness.Create();
        h.Runtime.ConfigOptions = [ModelOption()];

        await h.Run("/model nope");

        Assert.Contains("model-a, model-b", h.Output);
        Assert.Empty(h.Runtime.ConfigChanges);
    }

    [Fact]
    public async Task Compact_WhenTheAgentHasNoCompactCommand_ExplainsAndSendsNothing()
    {
        await using var h = Harness.Create();
        h.Runtime.AvailableCommands = [new AvailableCommand { Name = "review", Description = "x" }];

        await h.Run("/compact");

        Assert.Empty(h.Runtime.Prompts);
        Assert.Contains("does not announce a /compact command", h.Output);
    }

    [Fact]
    public async Task UnadvertisedAgentCommands_AreNotForwarded()
    {
        await using var h = Harness.Create();
        h.Runtime.AvailableCommands = [new AvailableCommand { Name = "review", Description = "x" }];

        await h.Run("/unadvertised");

        Assert.Empty(h.Runtime.Prompts);
        Assert.Contains("Unknown command", h.Output);
    }

    [Fact]
    public async Task AdvertisedCommand_ForwardsOriginalArgumentsAsPrompt()
    {
        await using var h = Harness.Create();
        h.Runtime.AvailableCommands = [new AvailableCommand { Name = "review", Description = "Review changes" }];
        h.Runtime.Succeed(StopReasons.EndTurn);

        await h.Run("/review Focus on ErrorHandling.cs  --detail");

        Assert.Equal("/review Focus on ErrorHandling.cs  --detail",
            Assert.IsType<TextContent>(Assert.Single(Assert.Single(h.Runtime.Prompts))).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClipboardImageIsDeliveredOnlyWhenCurrentAgentSupportsIt(bool supported)
    {
        await using var h = Harness.Create();
        var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1 };
        var reference = h.Pane.Services.GetRequiredService<ClipboardImageStore>().Add(png);
        h.Runtime.PromptCapabilities.Image = supported;
        h.Runtime.Succeed(StopReasons.EndTurn);
        await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["Describe @" + reference, CancellationToken.None])!;
        if (supported)
        {
            var image = Assert.Single(Assert.Single(h.Runtime.Prompts).OfType<ImageContent>());
            Assert.Equal(png, Convert.FromBase64String(image.Data));
        }
        else
        {
            Assert.Empty(h.Runtime.Prompts);
            Assert.Contains("does not support image prompts", h.Output);
        }
    }

    [Fact]
    public async Task AgentCommand_CannotOverrideNativeClearOrBlockedPlan()
    {
        await using var h = Harness.Create();
        h.Runtime.AvailableCommands = [new AvailableCommand { Name = "clear" }, new AvailableCommand { Name = "plan" }];
        await h.Run("/clear");
        await h.Run("/plan fix it");
        Assert.Equal(1, h.Runtime.NewConversations);
        Assert.Empty(h.Runtime.Prompts);
        Assert.Contains("not available", h.Output);
    }

    [Theory]
    [InlineData("/mcp", "/mcp is not available in an ACP agent pane")]
    [InlineData("/skills", "/skills is not available in an ACP agent pane")]
    [InlineData("/history", "/history is not available in an ACP agent pane")]
    [InlineData("/plan fix", "/plan is not available in an ACP agent pane")]
    public async Task BlockedCommands_AnswerWithTheSharedExplanation(string input, string expected)
    {
        await using var h = Harness.Create();

        await h.Run(input);

        Assert.Contains(expected, h.Output);
    }

    // ─────────── folder changes ───────────

    [Fact]
    public async Task ChangeDirectory_ImmediatelyRestartsOnlyThisAgent_AndRetainsTheTranscript()
    {
        await using var h = Harness.Create();
        var target = Path.Combine(h.Folder, "next");
        Directory.CreateDirectory(target);
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "old acp" });
        h.Runtime.Support = new AcpSessionSupport(false, true, true, false);
        var other = h.Pane.Workspace.Add(acpAgent: "other");
        var otherRuntime = new FakeRuntime();
        other.Services.GetRequiredService<AcpRuntimeHolder>().Runtime = otherRuntime;

        var run = h.Run("/change-directory " + target);
        await run;

        Assert.False(h.Menu.IsActive);
        Assert.DoesNotContain("Switch this agent", h.Output);
        Assert.True(AcpPaths.SameFolder(target, h.Root.ProjectRoot));
        Assert.Equal("old acp", Assert.Single(h.AcpMessages).Text);
        Assert.False(otherRuntime.Disposed);
        Assert.True(AcpPaths.SameFolder(h.Folder, other.Services.GetRequiredService<ProjectRootAccessor>().ProjectRoot));
        Assert.Equal(h.Runtime.SessionId, Field<AcpFolderChangeContext>(h.App, "_acpFolderChange").Resume!.SessionId);
        Assert.True(h.Runtime.Disposed);   // the old agent process ended; a new one starts in the new folder
        Assert.Contains("No ACP agent named", h.Output);
    }

    private static Task CompleteFolderChange(Harness h, AcpFolderChangeContext change)
    {
        SetField(h.App, "_acpFolderChange", change);
        return (Task)typeof(App).GetMethod("CompleteAcpFolderChangeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, [h.Runtime, change])!;
    }

    [Theory]
    [InlineData(AcpSessionOrigin.Resumed)]
    [InlineData(AcpSessionOrigin.Loaded)]
    public async Task ContinuedFolderSessionKeepsExistingHistoryWithoutReplayDuplicates(AcpSessionOrigin origin)
    {
        await using var h = Harness.Create();
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "existing history" });
        h.Runtime.SessionOrigin = origin;
        await CompleteFolderChange(h, new AcpFolderChangeContext("old-folder", h.Folder, "session-1", h.AcpMessages));
        Assert.Single(h.AcpMessages);
        Assert.False(h.Menu.IsActive);
        Assert.Contains($"Changed directory to {h.Folder}", h.Output);
        Assert.Contains("Switching to the new project — this conversation is kept.", h.Output);
        Assert.DoesNotContain("Before your next request", h.Output);
        Assert.Contains("old-folder", Field<string>(h.App, "_pendingAcpProjectNotice"));
        Assert.Null(Field<AcpFolderChangeContext?>(h.App, "_acpFolderChange"));
    }

    [Theory]
    [InlineData("Carry recent context", true)]
    [InlineData("Start fresh", false)]
    [InlineData(null, false)]
    public async Task FreshFolderSessionOffersOptionalContextWithoutClearingVisibleHistory(string? answer, bool carries)
    {
        await using var h = Harness.Create();
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "prior project topic" });
        var run = CompleteFolderChange(h, new AcpFolderChangeContext("old-folder", h.Folder, null, h.AcpMessages));
        await h.AnswerMenuAsync(answer!);
        await run;
        var note = Field<string>(h.App, "_pendingAcpProjectNotice");
        Assert.Equal(carries, note.Contains("prior project topic"));
        Assert.Contains("Re-read files", note);
        Assert.Single(h.AcpMessages);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FolderRestartIsCompactButInitialConnectionKeepsItsCard(bool compact)
    {
        await using var h = Harness.Create();
        var type = typeof(App).GetNestedType("StartupSink", BindingFlags.NonPublic)!;
        var sink = (IAcpStartupSink)Activator.CreateInstance(type, h.App, "claude", compact)!;
        sink.Connecting("claude");
        sink.Connected("Claude", ["important warning"]);
        Assert.Equal(!compact, h.Output.Contains("Connected"));
        Assert.Equal(!compact, h.Output.Contains("Connecting to"));
        Assert.Contains("important warning", h.Output);
    }

    [Fact]
    public async Task ProjectNoticeIsSentOnceBeforeOriginalCommandAndImagePrompt()
    {
        await using var h = Harness.Create();
        h.Runtime.SessionOrigin = AcpSessionOrigin.Resumed;
        h.Runtime.PromptCapabilities.Image = true;
        await CompleteFolderChange(h, new AcpFolderChangeContext("old-folder", h.Folder, "id", []));
        h.Runtime.Succeed(StopReasons.EndTurn);
        var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1 };
        var reference = h.Pane.Services.GetRequiredService<ClipboardImageStore>().Add(png);
        var command = "/review KeepCase @" + reference;
        await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, [command, CancellationToken.None])!;
        Assert.Equal(2, h.Runtime.Prompts.Count);
        Assert.Contains("Project folder changed", Assert.IsType<TextContent>(Assert.Single(h.Runtime.Prompts[0])).Text);
        Assert.Equal(command, Assert.IsType<TextContent>(h.Runtime.Prompts[1][0]).Text);
        Assert.Equal(png, Convert.FromBase64String(Assert.Single(h.Runtime.Prompts[1].OfType<ImageContent>()).Data));
        Assert.Null(Field<string?>(h.App, "_pendingAcpProjectNotice"));
        await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["next request", CancellationToken.None])!;
        Assert.Equal(3, h.Runtime.Prompts.Count);
    }

    [Fact]
    public async Task HostBridge_ExpandsAgentMentionsWithoutAttachingSameNamedFiles_AndDeliversInboxOnce()
    {
        await using var h = Harness.Create();
        var peer = h.Services.GetRequiredService<AgentWorkspace>().Add();
        peer.Name = "Buddy";
        File.WriteAllText(Path.Combine(h.Folder, "Buddy"), "This is a file, not the peer.");
        var holder = h.Pane.Services.GetRequiredService<AcpRuntimeHolder>();
        var jobs = h.Services.GetRequiredService<CliDelegations>();
        holder.Bridge = new AcpMcpBridge(h.Pane, jobs, new SnapshotStore(null));
        Assert.True(AcpPaneRestrictions.PickerShowsAgents(holder));
        jobs.Post(h.Pane.PersistKey, "Peer found orange comet.");
        h.Runtime.Succeed(StopReasons.EndTurn);
        await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["What is @Buddy working on?", CancellationToken.None])!;
        var prompt = Assert.Single(h.Runtime.Prompts);
        Assert.Empty(prompt.OfType<ResourceLink>());
        var text = string.Join("\n", prompt.OfType<TextContent>().Select(t => t.Text));
        Assert.Contains("Mentioned open agents (not files)", text);
        Assert.Contains("Peer found orange comet.", text);
        Assert.Equal("unchanged", jobs.WithInbox(h.Pane.PersistKey, "unchanged"));
        Assert.Contains(h.AcpMessages, m => m.Role == "user" && m.Text == "What is @Buddy working on?");
        Assert.DoesNotContain(h.AcpMessages, m => m.Text.Contains("Mentioned open agents"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HostTerminalsAreAdvertisedOnlyWhenEnabledForThisAcpAgent(bool enabled)
    {
        await using var h = Harness.Create();
        var config = h.Pane.Services.GetRequiredService<MandoCodeConfig>();
        config.AcpAgents["claude"] = new AcpAgentConfig { ClientTerminals = enabled };
        var handler = (AcpClientHandler)typeof(App).GetMethod("CreateAcpClientHandler", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, null)!;
        await using (handler) Assert.Equal(enabled, handler.Capabilities.Terminal);
    }

    [Theory]
    [InlineData("Continue with a recap", true, true)]
    [InlineData("Switch without a recap", true, false)]
    [InlineData("Cancel", false, false)]
    [InlineData(null, false, false)]
    public async Task AgentSwitchOffersSourceGeneratedRecapWithoutChangingEitherHistory(string? choice, bool proceeds, bool carries)
    {
        await using var h = Harness.Create();
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "Remember purple moon." });
        h.NativeMessages.Add(new ChatMsg { Role = "assistant", Text = "Original native history" });
        h.Runtime.Send(FakeRuntime.Text("Purple moon is the phrase to remember."));
        h.Runtime.Succeed(StopReasons.EndTurn);
        var run = (Task<(bool Proceed, ContextSnapshot? Snapshot, string? Error)>)typeof(App)
            .GetMethod("PrepareAgentHandoffAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, null)!;
        await h.AnswerMenuAsync(choice!);
        var result = await run;
        Assert.Equal(proceeds, result.Proceed);
        Assert.Equal(carries, result.Snapshot is not null);
        Assert.Equal(carries ? 1 : 0, h.Runtime.Prompts.Count);
        if (result.Snapshot is { } snapshot)
        {
            Assert.Equal("Purple moon is the phrase to remember.", snapshot.Recap);
            Assert.Equal(h.Folder, snapshot.ProjectRoot);
            Assert.Contains("ACP", snapshot.OriginModel);
        }
        Assert.False(h.Runtime.Disposed);
        Assert.Single(h.AcpMessages);
        Assert.Equal("Original native history", Assert.Single(h.NativeMessages).Text);
    }

    [Fact]
    public async Task FailedHandoffRecapKeepsTheSourceAgentAndConversation()
    {
        await using var h = Harness.Create();
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "Current conversation" });
        h.Runtime.Fail(new IOException("Provider is unavailable"));
        var run = (Task<(bool Proceed, ContextSnapshot? Snapshot, string? Error)>)typeof(App)
            .GetMethod("PrepareAgentHandoffAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, null)!;
        await h.AnswerMenuAsync("Continue with a recap");
        var result = await run;
        Assert.False(result.Proceed);
        Assert.Null(result.Snapshot);
        Assert.Contains("current agent was kept", result.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(h.Runtime.Disposed);
        Assert.Single(h.AcpMessages);
    }

    [Fact]
    public async Task NewAcpAgentSpellingRoutesToTheExistingHostCommandsAndPreservesArguments()
    {
        await using var h = Harness.Create();
        using var output = new StringWriter();
        var previous = Console.Out;
        try { Console.SetOut(output); await h.Run("/acp-agent list"); }
        finally { Console.SetOut(previous); }
        Assert.Contains("No ACP agents are configured", output.ToString());
        var parsed = CliCommand.Parse("/AcP-AgEnT CoDeX --new-panel");
        Assert.Equal("agent-acp", parsed.Name);
        Assert.Equal("CoDeX --new-panel", parsed.Arguments);
        Assert.Equal("agent-acp codex --new-panel", parsed.DispatchText);
        Assert.Equal("agent-acp-mode", CliCommand.Parse("/acp-agent-mode read-only").Name);
    }

    [Fact]
    public async Task AcpSnapshotSummarizerUsesConnectedAgentWithoutSendingQueuedImportsOrPrintingTheRecap()
    {
        await using var h = Harness.Create();
        var context = h.Pane.Services.GetRequiredService<SnapshotContext>();
        context.Queue(new ContextSnapshot(Guid.NewGuid(), DateTimeOffset.UtcNow, "Queued", "Ollama", "summary", "Not imported yet", 1, "old"));
        var pending = new PendingContextSnapshot("ACP", "user: Remember purple moon.", 1, h.Folder, null);
        h.Runtime.Send(FakeRuntime.Text("The user wants purple moon remembered."));
        h.Runtime.Succeed(StopReasons.EndTurn);
        var summary = await (Task<string>)typeof(App).GetMethod("SummarizeAcpSnapshotAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, [pending, CancellationToken.None])!;
        Assert.Equal("The user wants purple moon remembered.", summary);
        var text = Assert.IsType<TextContent>(Assert.Single(Assert.Single(h.Runtime.Prompts))).Text;
        Assert.Contains("Remember purple moon", text);
        Assert.Contains("Do not use tools", text);
        Assert.DoesNotContain("Not imported yet", text);
        Assert.Equal(1, context.QueuedCount);
        Assert.Empty(h.AcpMessages);
        Assert.DoesNotContain(summary, h.Output);
        Assert.Null(Field<CancellationTokenSource?>(h.App, "_requestCts"));
    }

    [Fact]
    public async Task SnapshotCaptureUsesOnlyTheVisibleAcpConversationAndHasNoNativeMemoryPayload()
    {
        await using var h = Harness.Create();
        h.NativeMessages.Add(new ChatMsg { Role = "user", Text = "Native conversation must stay private." });
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "Remember purple moon." });
        h.AcpMessages.Add(new ChatMsg { Role = "assistant", Text = "I will remember purple moon." });
        await (Task)typeof(App).GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, null)!;
        var context = h.Pane.Services.GetRequiredService<SnapshotContext>();
        var pending = Assert.IsType<PendingContextSnapshot>(context.Pending);
        Assert.Equal(2, pending.MessageCount);
        Assert.Equal(h.Folder, pending.ProjectRoot);
        Assert.Contains("ACP", pending.OriginModel);
        Assert.Contains("purple moon", pending.History);
        Assert.DoesNotContain("Native conversation", pending.History);
        Assert.Null(pending.HistoryJson);
        h.AcpMessages.Clear();
        await (Task)typeof(App).GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, null)!;
        Assert.Null(context.Pending);
    }

    [Fact]
    public async Task AcpSnapshotImportsSurviveCancellationAndAttachOnceWithoutExpandingRecapFiles()
    {
        await using var h = Harness.Create();
        var context = h.Pane.Services.GetRequiredService<SnapshotContext>();
        File.WriteAllText(Path.Combine(h.Folder, "secret.txt"), "Do not attach from recap.");
        context.Queue(new ContextSnapshot(Guid.NewGuid(), DateTimeOffset.UtcNow, "Prior work", "Ollama", "summary-model",
            "Remember purple moon. Refer to @secret.txt as old context.", 2, "old-project"));
        var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1 };
        var reference = h.Pane.Services.GetRequiredService<ClipboardImageStore>().Add(png);
        h.Runtime.PromptCapabilities.Image = true;
        async Task Send(string input) => await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, [input, CancellationToken.None])!;
        h.Runtime.Succeed(StopReasons.Cancelled);
        await Send("Use the recap @" + reference);
        Assert.Equal(1, context.QueuedCount);
        h.Runtime = new FakeRuntime();
        h.Runtime.PromptCapabilities.Image = true;
        SetField(h.App, "_acp", h.Runtime);
        h.Runtime.Succeed(StopReasons.EndTurn);
        await Send("Try again @" + reference);
        Assert.Equal(0, context.QueuedCount);
        var prompt = h.Runtime.Prompts[0];
        Assert.Contains("purple moon", string.Join("\n", prompt.OfType<TextContent>().Select(t => t.Text)));
        Assert.Empty(prompt.OfType<ResourceLink>());
        Assert.Equal(png, Convert.FromBase64String(Assert.Single(prompt.OfType<ImageContent>()).Data));
        await Send("Next request");
        Assert.DoesNotContain("purple moon", string.Join("\n", h.Runtime.Prompts[1].OfType<TextContent>().Select(t => t.Text)));
        Assert.DoesNotContain(h.AcpMessages, m => m.Text.Contains("Saved conversation context"));
    }

    [Fact]
    public async Task ProjectUpdateFailureKeepsSnapshotImportsForTheActualRequest()
    {
        await using var h = Harness.Create();
        var context = h.Pane.Services.GetRequiredService<SnapshotContext>();
        context.Queue(new ContextSnapshot(Guid.NewGuid(), DateTimeOffset.UtcNow, "Saved", "Ollama", "summary", "Purple moon", 2, "old"));
        SetField(h.App, "_pendingAcpProjectNotice", "project update");
        h.Runtime.Succeed(StopReasons.Cancelled);
        await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["Continue", CancellationToken.None])!;
        Assert.Equal(1, context.QueuedCount);
        Assert.DoesNotContain("Purple moon", Assert.IsType<TextContent>(Assert.Single(Assert.Single(h.Runtime.Prompts))).Text);
        h.Runtime.Succeed(StopReasons.EndTurn);
        await h.Run("/clear");
        Assert.Equal(0, context.QueuedCount);
    }

    [Fact]
    public async Task CancelledProjectUpdateKeepsNoticeAndDoesNotSendOriginalRequest()
    {
        await using var h = Harness.Create();
        SetField(h.App, "_pendingAcpProjectNotice", "project update");
        h.Runtime.Succeed(StopReasons.Cancelled);
        await (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["do work", CancellationToken.None])!;
        Assert.Single(h.Runtime.Prompts);
        Assert.Equal("project update", Field<string>(h.App, "_pendingAcpProjectNotice"));
        Assert.Contains("Your request was not sent", h.Output);
    }

    private sealed class ManualClock : TimeProvider
    {
        public long Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Ticks;
    }

    [Theory]
    [InlineData(29, StopReasons.EndTurn, false, "")]
    [InlineData(31, StopReasons.EndTurn, false, "\u001b]9;MandoCode: response finished\u0007")]
    [InlineData(31, StopReasons.EndTurn, true, "\u001b]9;MandoCode: claude: response finished\u0007")]
    [InlineData(31, StopReasons.Cancelled, false, "")]
    public async Task OnlyALongResponseNotifies(int seconds, string stopReason, bool severalPanes, string expected)
    {
        var clock = new ManualClock();
        await using var h = Harness.Create(services => services.AddSingleton(new TerminalNotifier(_ => "WezTerm", () => true, clock)));
        if (severalPanes) h.Pane.Workspace.Add();
        var startup = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        SetField(h.App, "_acpStart", startup.Task);
        var output = new StringWriter();
        using var scope = TuiConsole.Enter(h.Pane.Session, output);

        var send = (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["question", CancellationToken.None])!;
        clock.Ticks = TimeSpan.FromSeconds(seconds).Ticks;
        h.Runtime.Succeed(stopReason);
        startup.SetResult(true);
        await send;

        Assert.Equal(expected, output.ToString());
    }

    [Fact]
    public async Task ClearDiscardsAnyPendingFolderNoticeOrHandoff()
    {
        await using var h = Harness.Create();
        SetField(h.App, "_pendingAcpProjectNotice", "old project context");
        SetField(h.App, "_acpFolderChange", new AcpFolderChangeContext("old", h.Folder, "id", []));
        await h.Run("/clear");
        Assert.Null(Field<string?>(h.App, "_pendingAcpProjectNotice"));
        Assert.Null(Field<AcpFolderChangeContext?>(h.App, "_acpFolderChange"));
    }

    [Fact]
    public async Task ChangeDirectory_InvalidTarget_KeepsTheFolderAndTheAgent()
    {
        await using var h = Harness.Create();
        var target = Path.Combine(h.Folder, "next");
        h.AcpMessages.Add(new ChatMsg { Role = "user", Text = "old acp" });

        var run = h.Run("/change-directory " + target);
        await run;

        Assert.True(AcpPaths.SameFolder(h.Folder, h.Root.ProjectRoot));
        Assert.Single(h.AcpMessages);
        Assert.False(h.Runtime.Disposed);
    }

    [Fact]
    public async Task ChangeDirectory_ToTheSameFolder_AsksNothing()
    {
        await using var h = Harness.Create();

        await h.Run("/change-directory " + h.Folder);

        Assert.False(h.Menu.IsActive);
        Assert.Contains("already works in that folder", h.Output);
    }

    [Theory]
    [InlineData("cd next")]
    [InlineData("cd  next")]
    public async Task ShellCd_InAnAcpPane_GoesThroughTheSameFolderFlow(string line)
    {
        await using var h = Harness.Create();
        var target = Path.Combine(h.Folder, "next");
        Directory.CreateDirectory(target);

        var run = h.Shell(line);
        await run;

        Assert.True(AcpPaths.SameFolder(target, h.Root.ProjectRoot));
        Assert.True(h.Runtime.Disposed);
    }

    [Theory]
    [InlineData("cd", true)]
    [InlineData("cd ..", true)]
    [InlineData("cd src", true)]
    [InlineData("chdir src", false)]
    [InlineData("pushd src", false)]
    [InlineData("Set-Location src", false)]
    [InlineData("sl src", false)]
    [InlineData("cdx", false)]
    [InlineData("echo cd", false)]
    public void OnlyCd_IsAFolderChangeInTheShellLine(string line, bool isCd) =>
        Assert.Equal(isCd, ShellCommandHandler.TryParseCd(line, out _));

    [Fact]
    public async Task TheTrustHash_DoesNotDependOnTheFolder()
    {
        await using var h = Harness.Create();
        var config = new AcpAgentConfig { Command = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet" };
        var launcher = new AcpAgentLauncher(new InMemoryTrustStore());
        var a = Path.Combine(h.Folder, "a");
        var b = Path.Combine(h.Folder, "b");
        Directory.CreateDirectory(a);
        Directory.CreateDirectory(b);

        Assert.Equal(launcher.Prepare("x", config, a).Hash, launcher.Prepare("x", config, b).Hash);
    }

    // ─────────── --resume ───────────

    private static AcpResumeRequest? Take(Harness h) =>
        (AcpResumeRequest?)typeof(App).GetMethod("TakeResumeRequest", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, null);

    [Fact]
    public async Task Resume_UsesTheRememberedSessionOfThisFolder_Once()
    {
        await using var h = Harness.Create();
        var store = new AcpSessionStore(Path.Combine(h.Folder, "sessions.json"));
        store.Set("claude", h.Folder, "remembered-1");
        SetField(h.App, "_acpSessionStore", store);
        h.Pane.AcpResume = true;

        Assert.Equal("remembered-1", Take(h)?.SessionId);
        Assert.Null(Take(h));   // a later restart starts fresh
    }

    [Fact]
    public async Task Resume_WithNothingRemembered_StartsNewAndSaysSo()
    {
        await using var h = Harness.Create();
        SetField(h.App, "_acpSessionStore", new AcpSessionStore(Path.Combine(h.Folder, "sessions.json")));
        h.Pane.AcpResume = true;

        Assert.Null(Take(h));
        Assert.Contains("No earlier session", h.Output);
    }

    [Fact]
    public async Task Resume_IgnoresASessionRememberedForAnotherFolder()
    {
        await using var h = Harness.Create();
        var store = new AcpSessionStore(Path.Combine(h.Folder, "sessions.json"));
        store.Set("claude", Path.Combine(h.Folder, "elsewhere"), "other-folder");
        SetField(h.App, "_acpSessionStore", store);
        h.Pane.AcpResume = true;

        Assert.Null(Take(h));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelledSessionPickerKeepsTheCurrentPaneRuntimeAndMessages(bool newPanel)
    {
        await using var h = Harness.Create();
        h.Pane.Services.GetRequiredService<MandoCodeConfig>().AcpAgents["claude"] = new AcpAgentConfig { Command = "unused" };
        h.Runtime.Support = new(true, true, true, false);
        h.Runtime.Sessions = [new() { SessionId = "a", Cwd = h.Folder }, new() { SessionId = "b", Cwd = h.Folder }];
        h.AcpMessages.Add(new() { Role = "user", Text = "Keep my conversation" });
        var paneCount = h.Pane.Workspace.Panes.Count;
        var host = (IAcpPaneHost)Activator.CreateInstance(typeof(App).GetNestedType("PaneHost", BindingFlags.NonPublic)!, h.App)!;
        var switchTask = newPanel ? host.OpenPaneAsync("claude", true) : host.SwitchAsync("claude", true);
        await h.AnswerMenuAsync("");
        Assert.Contains("cancelled", await switchTask);
        Assert.Same(h.Runtime, Field<IAcpAgentRuntime>(h.App, "_acp"));
        Assert.False(h.Runtime.Disposed);
        Assert.Equal("Keep my conversation", Assert.Single(h.AcpMessages).Text);
        Assert.Equal(paneCount, h.Pane.Workspace.Panes.Count);
        Assert.Equal(AgentRuntime.Acp, h.Pane.Runtime);
    }

    [Fact]
    public async Task ExplicitResumeIdWorksWithoutPersistenceAndRetainsSelectedFolder()
    {
        await using var h = Harness.Create();
        h.Pane.Services.GetRequiredService<MandoCodeConfig>().AllowPersistence = false;
        h.Pane.AcpResume = true;
        h.Pane.AcpResumeSessionId = "selected";
        h.Pane.AcpResumeFolder = Path.Combine(h.Folder, "selected-project");
        Assert.Equal("selected", Take(h)?.SessionId);
        Assert.Equal(Path.Combine(h.Folder, "selected-project"), h.Root.ProjectRoot);
        Assert.Null(h.Pane.AcpResumeSessionId);
        Assert.Null(Take(h));
    }

    [Fact]
    public async Task InputTypedDuringReplayWaitsAndFollowsRestoredMessagesWithoutResendingThem()
    {
        await using var h = Harness.Create();
        var startup = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        SetField(h.App, "_acpStart", startup.Task);
        var send = (Task)typeof(App).GetMethod("ProcessAcpRequestAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(h.App, ["New question", CancellationToken.None])!;
        Assert.Empty(h.Runtime.Prompts);
        Assert.Empty(h.AcpMessages);
        h.AcpMessages.Add(new() { Role = "user", Text = "Restored question" });
        h.AcpMessages.Add(new() { Role = "assistant", Text = "Restored answer" });
        h.Runtime.Succeed(StopReasons.EndTurn);
        startup.SetResult(true);
        await send;
        Assert.Equal("New question", h.AcpMessages[2].Text);
        var prompt = string.Join("\n", Assert.Single(h.Runtime.Prompts).OfType<TextContent>().Select(t => t.Text));
        Assert.Contains("New question", prompt);
        Assert.DoesNotContain("Restored question", prompt);
        Assert.DoesNotContain("Restored answer", prompt);
    }

    [Fact]
    public async Task LoadedHistoryRendersMessagesToolsAndPlansWithoutStartingWork()
    {
        await using var h = Harness.Create();
        var history = new AcpHistoryCollector();
        history.Add(new UserMessageChunk { Content = new TextContent("Earlier question") });
        history.Add(new ToolCall { ToolCallId = "read", Title = "Read previous file", Status = ToolCallStatuses.Completed });
        history.Add(new Plan { Entries = [new PlanEntry { Content = "Previous plan step", Status = PlanEntryStatuses.Completed }] });
        history.Add(new AgentMessageChunk { Content = new TextContent("Earlier answer") });
        SetField(h.App, "_acpHistory", history);
        SetField(h.App, "_acpTools", new AcpToolActivityStore(h.Pane.Session.UpdateAcpTool));
        SetField(h.App, "_acpTranscript", new AcpTranscriptAdapter(_ => new Spectre.Console.Text("diff"), h.Folder));
        h.Runtime.SessionOrigin = AcpSessionOrigin.Loaded;
        typeof(App).GetMethod("AnnounceSession", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(h.App, [h.Runtime]);
        Assert.Contains("Earlier question", h.Output);
        Assert.Contains("Earlier answer", h.Output);
        Assert.Contains("Read previous file", h.Output);
        Assert.Contains("Previous plan step", h.Output);
        Assert.Contains("end of restored conversation", h.Output);
        Assert.Equal(2, h.AcpMessages.Count);
        Assert.Empty(h.Runtime.Prompts);
        Assert.False((bool)typeof(App).GetProperty("HasActiveWork", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(h.App)!);
    }

    [Fact]
    public void HistoryCollector_MergesChunksPerSpeaker_AndSkipsTheRest()
    {
        var collector = new AcpHistoryCollector();
        collector.Add(new UserMessageChunk { Content = new TextContent("hel") });
        collector.Add(new UserMessageChunk { Content = new TextContent("lo") });
        collector.Add(new AgentMessageChunk { Content = new TextContent("hi ") });
        collector.Add(new AgentThoughtChunk { Content = new TextContent("thinking") });
        collector.Add(new AgentMessageChunk { Content = new TextContent("there") });
        collector.Add(new UserMessageChunk { Content = new TextContent("bye") });

        Assert.Collection(collector.Messages(),
            m => { Assert.Equal("user", m.Role); Assert.Equal("hello", m.Text); },
            m => { Assert.Equal("assistant", m.Role); Assert.Equal("hi there", m.Text); },
            m => { Assert.Equal("user", m.Role); Assert.Equal("bye", m.Text); });
    }
}
