using HtmlAgilityPack;
using MandoCode.Services;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Rendering;
using RazorConsole.Core.Vdom;
using System.Net;
using System.Reflection;
using MandoCode.Components;
using MandoCode.Services.Acp;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MandoCode.Tests.Acp;

[Trait("Category", "Component")]
public class AcpSessionPanelTests
{
    private static AcpSessionPickerState State(int count = 3) => new("claude", Path.Combine(Path.GetTempPath(), "MandoCode"),
        Enumerable.Range(0, count).Select(i => new AcpChoice("opaque-private-id-" + i, Spectre.Console.Color.Grey,
            "Conversation " + i, "Dec 1 · 9:57 PM")).ToArray());

    [Fact]
    public async Task PanelShowsTitlesLocalDatesAndHelpWithoutSessionIds()
    {
        await using var services = AcpTestHost.Services();
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var panel = await renderer.RenderComponentAsync<AcpSessionPickerPanel>(ParameterView.FromDictionary(new Dictionary<string, object?>
            { ["State"] = State(), ["Width"] = 80, ["Height"] = 24 }));
            var html = WebUtility.HtmlDecode(panel.ToHtmlString());
            Assert.Contains("Continue with Claude", html);
            Assert.Contains("Conversation 0", html);
            Assert.Contains("Dec 1 · 9:57 PM", html);
            Assert.Contains("3 conversations", html);
            Assert.Contains("Enter Continue", html);
            Assert.Contains("Esc Cancel", html);
            Assert.DoesNotContain("opaque-private-id", html);
        });
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(28, 10)]
    [InlineData(24, 5)]
    public async Task LongListScrollsAndSelectsTheOpaqueIdAtNarrowSizes(int width, int height)
    {
        await using var services = AcpTestHost.Services();
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            AcpSessionPickerPanel panel = null!;
            string? selected = null; var cancelled = false;
            var root = await renderer.RenderComponentAsync<Host>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["State"] = State(30), ["Width"] = width, ["Height"] = height,
                ["Capture"] = (Action<AcpSessionPickerPanel>)(p => panel = p),
                ["Select"] = (Action<string>)(s => selected = s), ["Close"] = (Action)(() => cancelled = true)
            }));
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            async Task Key(string key)
            {
                await (Task)typeof(AcpSessionPickerPanel).GetMethod("Key", flags)!.Invoke(panel, [new KeyboardEventArgs { Key = key }])!;
                typeof(ComponentBase).GetMethod("StateHasChanged", flags)!.Invoke(panel, null);
            }
            await Key("End");
            var html = WebUtility.HtmlDecode(root.ToHtmlString());
            Assert.Contains("Conversation 29", html);
            Assert.DoesNotContain("Conversation 0", html);
            Assert.DoesNotContain("opaque-private-id", html);
            Assert.Contains("Esc", html);
            await Key("Enter"); Assert.Equal("opaque-private-id-29", selected);
            await Key("Home"); await Key("ArrowDown"); await Key("Enter");
            Assert.Equal("opaque-private-id-1", selected);
            await Key("Escape"); Assert.True(cancelled);
        });
    }

    [Fact]
    public async Task SessionPanelReplacesConversationAndBottomMenuInsteadOfLeavingAGap()
    {
        await using var services = AcpTestHost.Services();
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var shell = await renderer.RenderComponentAsync<ChatShell>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["SessionPickerOpen"] = true,
                ["SessionPicker"] = (RenderFragment)(b => b.AddContent(0, "SESSION_PANEL")),
                ["Header"] = (RenderFragment)(b => b.AddContent(0, "STARTUP_BANNER")),
                ["Footer"] = (RenderFragment)(b => b.AddContent(0, "BOTTOM_MENU"))
            }));
            var html = shell.ToHtmlString();
            Assert.Contains("SESSION_PANEL", html);
            Assert.DoesNotContain("STARTUP_BANNER", html);
            Assert.DoesNotContain("BOTTOM_MENU", html);
        });
    }

    [Theory]
    [InlineData(100, 30)]
    [InlineData(28, 10)]
    public async Task ControlsPaintAtBottomRightOutsideTheSessionList(int width, int height)
    {
        await using var services = AcpTestHost.Services();
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var panel = await renderer.RenderComponentAsync<AcpSessionPickerPanel>(ParameterView.FromDictionary(new Dictionary<string, object?>
            { ["State"] = State(), ["Width"] = width, ["Height"] = height }));
            var document = new HtmlDocument(); document.LoadHtml(panel.ToHtmlString());
            var vdom = VNode.CreateRegion();
            foreach (var child in document.DocumentNode.ChildNodes)
                if (TuiLayoutTests.ToVNode(child) is { } node) vdom.AddChild(node);
            var widgets = scope.ServiceProvider.GetRequiredService<WidgetTranslationContext>();
            var layout = new LayoutEngine().Layout(widgets.Translate(vdom), new BoxConstraints(width, width, height, height));
            var frame = TuiLayoutTests.Render(layout.PaintToRenderable(), width);
            var rows = frame.Replace("\r", "").TrimEnd('\n').Split('\n');
            Assert.Equal(height, rows.Length);
            Assert.Contains("Esc", rows[^1]);
            Assert.True(rows[^1].StartsWith(' '), frame);
            Assert.Equal(width, RazorConsole.Core.Input.TextSelectionState.CellWidth(rows[^1]));
            Assert.DoesNotContain("Conversation", rows[^1]);
        });
    }

    [Fact]
    public async Task WorkspaceChromeHidesAndReturnsWithoutDisposingTheConversation()
    {
        await using var services = AcpTestHost.Services();
        await using var scope = services.CreateAsyncScope();
        var registry = services.GetRequiredService<WorkspaceRegistry>();
        var workspace = registry.Active;
        var pane = workspace.Add();
        var menu = pane.Services.GetRequiredService<ApprovalSelectCoordinator>();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Probe body = null!;
            RenderFragment<AgentPane> content = _ => b =>
            {
                b.OpenComponent<Probe>(0); b.AddComponentReferenceCapture(1, p => body = (Probe)p); b.CloseComponent();
            };
            var root = await renderer.RenderComponentAsync<TerminalWorkspaceView>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["AgentBody"] = content }));
            var original = body;
            Assert.Contains("WORKSPACES", root.ToHtmlString());
            var request = menu.RequestAsync([], sessionPicker: State());
            workspace.Refresh();
            await Task.Yield();
            var picking = root.ToHtmlString();
            Assert.DoesNotContain("WORKSPACES", picking);
            Assert.DoesNotContain("AGENTS", picking);
            Assert.DoesNotContain("Agent Settings", picking);
            Assert.Contains("CONVERSATION_BODY", picking);
            Assert.Same(original, body); Assert.False(original.Disposed);
            menu.Cancel(); await request; workspace.Refresh(); await Task.Yield();
            var restored = root.ToHtmlString();
            Assert.Contains("WORKSPACES", restored);
            Assert.Contains("AGENTS", restored);
            Assert.Contains("Agent Settings", restored);
            Assert.Same(original, body); Assert.False(original.Disposed);
        });
    }

    public sealed class Probe : ComponentBase, IDisposable
    {
        public bool Disposed;
        protected override void BuildRenderTree(RenderTreeBuilder b) => b.AddContent(0, "CONVERSATION_BODY");
        public void Dispose() => Disposed = true;
    }

    public sealed class Host : ComponentBase
    {
        [Parameter] public AcpSessionPickerState State { get; set; } = default!;
        [Parameter] public int Width { get; set; }
        [Parameter] public int Height { get; set; }
        [Parameter] public Action<AcpSessionPickerPanel> Capture { get; set; } = default!;
        [Parameter] public Action<string> Select { get; set; } = default!;
        [Parameter] public Action Close { get; set; } = default!;
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<AcpSessionPickerPanel>(0);
            b.AddAttribute(1, "State", State); b.AddAttribute(2, "Width", Width); b.AddAttribute(3, "Height", Height);
            b.AddAttribute(4, "OnSelect", EventCallback.Factory.Create<string>(this, Select));
            b.AddAttribute(5, "OnClose", EventCallback.Factory.Create(this, Close));
            b.AddComponentReferenceCapture(6, p => Capture((AcpSessionPickerPanel)p)); b.CloseComponent();
        }
    }
}
