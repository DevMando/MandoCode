using System.Reflection;
using MandoCode.Components;
using MandoCode.Models;
using MandoCode.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using RazorConsole.Core;
using RazorConsole.Core.Input;
using RazorConsole.Core.Rendering;
using RazorConsole.Core.Vdom;
using Xunit;

namespace MandoCode.Tests;

[Trait("Category", "Component")]
public sealed class LiveTranscriptTests
{
    [Fact]
    public async Task RepeatedExpansionAndScrollDoesNotDuplicateTranscriptNodes()
    {
        var registrations = new ServiceCollection().AddLogging();
        registrations.AddRazorConsoleServices();
        registrations.AddSingleton<ITerminalViewport>(new Viewport());
        Program.RegisterAgentServices(registrations, new MandoCodeConfig { AllowPersistence = false }, Path.GetTempPath());
        await using var services = registrations.BuildServiceProvider();
        var session = services.GetRequiredService<AgentWorkspace>().Add().Session;
        for (var line = 0; line < 60; line++) session.Append(new Spectre.Console.Text($"Earlier transcript line {line}"));
        session.AppendAgentExchange("Raycast to Decoy\nUnique weather request", Spectre.Console.Color.Purple, "q1", "Completed");
        session.AppendAgentDetail("q1", "Reply", new Spectre.Console.Text("Unique weather reply"));
        session.AppendAgentExchange("Decoy · Reply sent\nResponse delivered to the requesting agent.", Spectre.Console.Color.Purple, "q1", "Completed");
        session.AppendSpaced(new Spectre.Console.Text("Final user answer"));
        var group = Assert.Single(session.Snapshot().Entries, e => e.AgentActivity is not null).AgentActivity!;
        var type = typeof(RazorConsole.Core.Focus.FocusManager).Assembly.GetType("RazorConsole.Core.Rendering.ConsoleRenderer")!;
        var instance = ActivatorUtilities.CreateInstance(services, type, new ConsoleAppOptions { RenderingPipeline = RazorConsoleRenderingPipeline.WidgetLayout });
        await using var renderer = (IAsyncDisposable)instance;
        Host host = null!;
        var mount = type.GetMethods().Single(m => m.Name == "MountComponentAsync" && m.IsGenericMethodDefinition);
        await (Task)mount.MakeGenericMethod(typeof(Host)).Invoke(instance, [ParameterView.FromDictionary(new Dictionary<string, object?> { ["Session"] = session, ["Ready"] = (Action<Host>)(value => host = value) }), CancellationToken.None])!;
        var dispatcher = (Dispatcher)type.GetProperty("Dispatcher")!.GetValue(instance)!;
        var refresh = type.GetMethod("RefreshSnapshot", BindingFlags.NonPublic | BindingFlags.Instance)!;
        for (var i = 0; i < 12; i++)
        {
            if (i == 3)
            {
                await dispatcher.InvokeAsync(() =>
                {
                    session.AppendAgentDetail("q1", "Delivered", new Spectre.Console.Text("Late delivery acknowledgement"), "Completed");
                    host.Refresh();
                });
            }
            await dispatcher.InvokeAsync(() => host.Toggle(group));
            await dispatcher.InvokeAsync(() => host.View.Scroll(i % 2 == 0 ? "PageUp" : "ArrowDown"));
            var snapshot = refresh.Invoke(instance, null)!;
            var root = (VNode)snapshot.GetType().GetProperty("Root")!.GetValue(snapshot)!;
            var ids = Flatten(root).Where(n => n.Attributes.ContainsKey("data-transcript-entry")).Select(n => n.Attributes["data-transcript-entry"]).ToArray();
            Assert.Equal(group.Expanded ? (i >= 3 ? 65 : 64) : 61, ids.Length);
            Assert.Equal(ids.Length, ids.Distinct().Count());
            var renderable = (Spectre.Console.Rendering.IRenderable)snapshot.GetType().GetProperty("Renderable")!.GetValue(snapshot)!;
            using var writer = new StringWriter();
            var console = Spectre.Console.AnsiConsole.Create(new Spectre.Console.AnsiConsoleSettings { Out = new Spectre.Console.AnsiConsoleOutput(writer), Ansi = Spectre.Console.AnsiSupport.No });
            console.Profile.Width = 100;
            console.Profile.Height = 24;
            console.Write(renderable);
            var frame = writer.ToString();
            Assert.True(frame.Split("Unique weather request", StringSplitOptions.None).Length <= 2, frame);
            Assert.True(frame.Split("Response delivered to the requesting agent.", StringSplitOptions.None).Length <= 2, frame);
            Assert.True(frame.Split("Late delivery acknowledgement", StringSplitOptions.None).Length <= 2, frame);
            await dispatcher.InvokeAsync(() => host.View.Scroll("End"));
            snapshot = refresh.Invoke(instance, null)!;
            renderable = (Spectre.Console.Rendering.IRenderable)snapshot.GetType().GetProperty("Renderable")!.GetValue(snapshot)!;
            writer.GetStringBuilder().Clear();
            console.Write(renderable);
            if (group.Expanded) Assert.Contains("Unique weather request", writer.ToString());
        }
    }
    [Theory]
    [InlineData(2)]
    [InlineData(60)]
    public async Task PinnedOutputIsShownFromItsBeginningUntilUnpinned(int earlierLines)
    {
        var registrations = new ServiceCollection().AddLogging();
        registrations.AddRazorConsoleServices();
        registrations.Configure<ConsoleAppOptions>(o => o.RenderingPipeline = RazorConsoleRenderingPipeline.WidgetLayout);
        Program.RegisterAgentServices(registrations, new MandoCodeConfig { AllowPersistence = false }, Path.GetTempPath());
        var assembly = typeof(TerminalMouseEvent).Assembly;
        var monitor = assembly.GetType("RazorConsole.Core.Rendering.TerminalMonitor", true)!;
        registrations.AddSingleton(monitor, Activator.CreateInstance(monitor, BindingFlags.Instance | BindingFlags.NonPublic,
            null, [100, 24], null)!);
        await using var services = registrations.BuildServiceProvider();
        var session = services.GetRequiredService<TuiSession>();
        for (var line = 0; line < earlierLines; line++) session.Append(new Spectre.Console.Text($"Earlier line {line}."));
        ChatHost chat = null!;
        var renderer = services.GetRequiredService(assembly.GetType("RazorConsole.Core.Rendering.ConsoleRenderer", true)!);
        var mount = renderer.GetType().GetMethods().Single(m => m.Name == "MountComponentAsync" && m.IsGenericMethodDefinition);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Ready"] = (Action<ChatHost>)(value => chat = value) });
        await (Task)mount.MakeGenericMethod(typeof(ChatHost)).Invoke(renderer, [parameters, CancellationToken.None])!;
        var refresh = renderer.GetType().GetMethod("RefreshSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dispatcher = (Dispatcher)renderer.GetType().GetProperty("Dispatcher")!.GetValue(renderer)!;
        VNode Transcript() => Flatten(WidgetRendererHarness.Root(refresh.Invoke(renderer, null)!))
            .Single(n => n.Attributes.ContainsKey("data-scroll-id"));
        int Maximum() => services.GetRequiredService<ScrollableLayoutCoordinator>().GetMaxOffset(Transcript().Attributes["data-scroll-id"]);
        Maximum();
        var shell = (ChatShell)typeof(ChatHost).GetField("_shell", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chat)!;
        await dispatcher.InvokeAsync(shell.PinNextOutput);
        for (var line = 0; line < 80; line++) session.Append(new Spectre.Console.Text($"Help line {line}."));
        await Task.Delay(400);

        var offset = int.Parse(Transcript().Attributes["data-offset"]!);
        // The view starts at the end of the earlier lines: the first help line, not the last.
        Assert.Equal(earlierLines, offset);
        Assert.True(Maximum() > offset);

        await dispatcher.InvokeAsync(shell.Unpin);
        Assert.Equal(int.MaxValue.ToString(), Transcript().Attributes["data-offset"]);
    }

    [Fact]
    public async Task ConversationShortcutsAndWheelScrollWithoutChangingPromptHistory()
    {
        var registrations = new ServiceCollection().AddLogging();
        registrations.AddRazorConsoleServices();
        registrations.Configure<ConsoleAppOptions>(o => o.RenderingPipeline = RazorConsoleRenderingPipeline.WidgetLayout);
        Program.RegisterAgentServices(registrations, new MandoCodeConfig { AllowPersistence = false }, Path.GetTempPath());

        // Use the same renderer for layout, mouse hit testing and event dispatch.
        var assembly = typeof(TerminalMouseEvent).Assembly;
        var monitor = assembly.GetType("RazorConsole.Core.Rendering.TerminalMonitor", true)!;
        registrations.AddSingleton(monitor, Activator.CreateInstance(monitor, BindingFlags.Instance | BindingFlags.NonPublic,
            null, [100, 24], null)!);
        await using var services = registrations.BuildServiceProvider();
        var session = services.GetRequiredService<TuiSession>();
        for (var i = 0; i < 60; i++) session.Append(new Spectre.Console.Text($"Transcript line {i}"));
        var input = services.GetRequiredService<InputStateMachine>();
        input.SubmitInput("/help");
        input.BeginNewInput();
        Assert.True(input.HasHistory);
        ChatHost chat = null!;
        var renderer = services.GetRequiredService(assembly.GetType("RazorConsole.Core.Rendering.ConsoleRenderer", true)!);
        var mount = renderer.GetType().GetMethods().Single(m => m.Name == "MountComponentAsync" && m.IsGenericMethodDefinition);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Ready"] = (Action<ChatHost>)(value => chat = value) });
        await (Task)mount.MakeGenericMethod(typeof(ChatHost)).Invoke(renderer, [parameters, CancellationToken.None])!;
        var mouse = services.GetRequiredService(assembly.GetType("RazorConsole.Core.Input.MouseEventManager", true)!);
        var refresh = renderer.GetType().GetMethod("RefreshSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        VNode Transcript() => Flatten(WidgetRendererHarness.Root(refresh.Invoke(renderer, null)!))
            .Single(n => n.Attributes.ContainsKey("data-scroll-id"));
        Task Wheel(int y, int delta) => (Task)mouse.GetType().GetMethod("HandleAsync")!.Invoke(mouse,
            [new TerminalMouseEvent(TerminalMouseKind.Wheel, 8, y, DeltaY: delta), CancellationToken.None])!;

        var viewport = Transcript();
        var maximum = services.GetRequiredService<ScrollableLayoutCoordinator>().GetMaxOffset(viewport.Attributes["data-scroll-id"]);
        Assert.InRange(maximum, 7, 1000);
        await Wheel(22, -3); // prompt
        Assert.Equal((maximum - 3).ToString(), Transcript().Attributes["data-offset"]);
        await Wheel(5, -3); // transcript
        Assert.Equal((maximum - 6).ToString(), Transcript().Attributes["data-offset"]);
        await Wheel(5, 3);
        Assert.Equal((maximum - 3).ToString(), Transcript().Attributes["data-offset"]);
        await Wheel(22, 3);
        Assert.Equal(int.MaxValue.ToString(), Transcript().Attributes["data-offset"]);

        var dispatcher = (Dispatcher)renderer.GetType().GetProperty("Dispatcher")!.GetValue(renderer)!;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var preview = typeof(PromptInput).GetMethod("PreviewKey", flags)!;
        var composer = (PromptComposerState)typeof(PromptInput).GetField("_composer", flags)!.GetValue(chat.Prompt)!;
        Task Key(string key, bool alt = false, bool ctrl = false) => dispatcher.InvokeAsync(async () =>
        {
            var args = new KeyboardEventArgs { Key = key, AltKey = alt, CtrlKey = ctrl };
            Assert.True(await (Task<bool>)preview.Invoke(chat.Prompt, [args])!);
        });
        void Offset(int expected) => Assert.Equal(expected.ToString(), Transcript().Attributes["data-offset"]);
        var layout = services.GetRequiredService<IVNodeLayoutAccessor>().GetLayoutByVNodeIdOrDefault(viewport.ID);
        var half = layout?.Height / 2 ?? 0;
        Assert.InRange(half, 1, 11);

        await Key("ArrowUp");
        Offset(maximum - 1);
        await Key("ArrowDown");
        Offset(int.MaxValue);
        await Key("Home", ctrl: true);
        Offset(0);
        await Key("UpArrow");
        Offset(0);
        await Key("PageDown");
        Offset(half);
        await Key("PageUp");
        Offset(0);
        await Key("DownArrow");
        Offset(1);
        await Key("End", ctrl: true);
        Offset(int.MaxValue);

        Assert.Equal("unfinished draft", composer.Buffer.Text);
        await Key("ArrowUp", alt: true);
        Assert.Equal("/help", composer.Buffer.Text);
        await Key("ArrowDown", alt: true);
        Assert.Equal("unfinished draft", composer.Buffer.Text);
        Offset(int.MaxValue);
    }

    public sealed class ChatHost : ComponentBase
    {
        [Parameter] public Action<ChatHost> Ready { get; set; } = default!;
        private ChatShell _shell = default!;
        public PromptInput Prompt { get; private set; } = default!;
        protected override void OnInitialized() => Ready(this);
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<ChatShell>(0);
            builder.AddAttribute(1, "Footer", (RenderFragment)(footer =>
            {
                footer.OpenComponent<PromptInput>(0);
                footer.AddAttribute(1, "InitialValue", "unfinished draft");
                footer.AddAttribute(2, "OnScroll", EventCallback.Factory.Create<string>(this, key => _shell.Scroll(key)));
                footer.AddComponentReferenceCapture(3, value => Prompt = (PromptInput)value);
                footer.CloseComponent();
            }));
            builder.AddComponentReferenceCapture(2, value => _shell = (ChatShell)value);
            builder.CloseComponent();
        }
    }

    public sealed class Host : ComponentBase
    {
        [Parameter] public TuiSession Session { get; set; } = default!;
        [Parameter] public Action<Host> Ready { get; set; } = default!;
        public ConversationView View { get; private set; } = default!;
        protected override void OnInitialized() => Ready(this);
        public void Refresh() => StateHasChanged();
        public void Toggle(AgentExchange group) { group.Expanded = !group.Expanded; StateHasChanged(); }
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<ConversationView>(0);
            builder.AddAttribute(1, "Entries", Session.Snapshot().Entries);
            builder.AddComponentReferenceCapture(2, value => View = (ConversationView)value);
            builder.CloseComponent();
        }
    }
    private static IEnumerable<VNode> Flatten(VNode node)
    {
        yield return node;
        foreach (var child in node.Children) foreach (var nested in Flatten(child)) yield return nested;
    }
    private sealed class Viewport : ITerminalViewport
    {
        public int Width => 100;
        public int Height => 24;
        public event Action? OnResized { add { } remove { } }
    }
}
