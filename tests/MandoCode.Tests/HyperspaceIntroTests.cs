using HtmlAgilityPack;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;
using System.Reflection;
using MandoCode.Components;
using MandoCode.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RazorConsole.Core;
using RazorConsole.Core.Rendering;
using Spectre.Console;
using Xunit;

namespace MandoCode.Tests;

public class HyperspaceIntroTests
{
    [Fact]
    public void IntroCanStartOnlyOnceEvenWithConcurrentMounts()
    {
        var intro = new StartupIntroState(true);
        var successes = 0;
        Parallel.For(0, 30, _ => { if (intro.TryBegin()) Interlocked.Increment(ref successes); });
        Assert.Equal(1, successes);
        Assert.False(new StartupIntroState(false).TryBegin());
    }

    [Theory]
    [InlineData(100, 30)]
    [InlineData(24, 8)]
    [InlineData(1, 1)]
    public void SceneFramesStayInsideTheirBoundsAndEmitNoTerminalControls(int width, int height)
    {
        var scene = new HyperspaceScene();
        foreach (var time in new[] { 0.1, 1.5, 3.4, 5.0 })
        {
            var frame = scene.Frame(width, height, time);
            var rendered = TuiLayoutTests.Render(frame, width);
            Assert.DoesNotContain('\u001b', rendered);
            var rows = rendered.Replace("\r", "").TrimEnd('\n').Split('\n');
            Assert.True(rows.Length <= height, rendered);
            Assert.All(rows, row => Assert.True(RazorConsole.Core.Input.TextSelectionState.CellWidth(row) <= width, row));
        }
    }

    [Fact]
    public void SceneEvolvesAndResolvesIntoTheSharedLogo()
    {
        var scene = new HyperspaceScene();
        var stars = TuiLayoutTests.Render(scene.Frame(100, 30, 0.7), 100);
        var warp = TuiLayoutTests.Render(scene.Frame(100, 30, 2.1), 100);
        var logo = TuiLayoutTests.Render(scene.Frame(100, 30, 5), 100);
        Assert.NotEqual(stars, warp);
        Assert.Contains(MandoCodeLogo.Lines[0].Trim(), logo);
        Assert.Contains("PRESS ANY KEY TO SKIP", logo);
    }

    [Fact]
    public void FrameAlsoClipsWhenItsParentAllocatesLessWidth()
    {
        var frame = new HyperspaceScene().Frame(100, 30, 5);
        var text = TuiLayoutTests.Render(frame, 28);
        Assert.All(text.Replace("\r", "").Split('\n'), line => Assert.True(line.Length <= 28));
    }

    [Fact]
    public async Task ProductionRendererPaintsTheIntroBeforeAnyAgentExists()
    {
        await using var services = Acp.AcpTestHost.Services();
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<HyperspaceAnimation>(ParameterView.FromDictionary(new Dictionary<string, object?>
            { ["Width"] = 60, ["Height"] = 16 }));
            var document = new HtmlDocument(); document.LoadHtml(root.ToHtmlString());
            var vdom = VNode.CreateRegion();
            foreach (var child in document.DocumentNode.ChildNodes)
                if (TuiLayoutTests.ToVNode(child) is { } node) vdom.AddChild(node);
            var widgets = scope.ServiceProvider.GetRequiredService<WidgetTranslationContext>();
            var layout = new LayoutEngine().Layout(widgets.Translate(vdom), new BoxConstraints(60, 60, 16, 16));
            var frame = TuiLayoutTests.Render(layout.PaintToRenderable(), 60);
            Assert.DoesNotContain("E N T E R I N G", frame);
            Assert.DoesNotContain("S I G N A L", frame);
            Assert.Contains("PRESS ANY KEY TO SKIP", frame);
            Assert.Empty(services.GetRequiredService<WorkspaceRegistry>().Active.Panes);
        });
    }

    [Fact]
    public void RetroShineChangesOnlyLogoColorAndLeavesTheFinalGradientIntact()
    {
        var scene = new HyperspaceScene();
        var before = scene.Frame(100, 30, 4.35);
        var shining = scene.Frame(100, 30, 5.2);
        var after = scene.Frame(100, 30, 6.8);
        Assert.Equal(TuiLayoutTests.Render(before, 100), TuiLayoutTests.Render(shining, 100));
        Assert.Equal(TuiLayoutTests.Render(before, 100), TuiLayoutTests.Render(after, 100));
        string Colored(AsciiAnimationFrame frame)
        {
            var writer = new StringWriter();
            var console = Spectre.Console.AnsiConsole.Create(new AnsiConsoleSettings
            { Out = new AnsiConsoleOutput(writer), Ansi = AnsiSupport.Yes, ColorSystem = ColorSystemSupport.TrueColor });
            console.Profile.Capabilities.Ansi = true;
            console.Profile.Width = 100;
            console.Write(frame);
            return writer.ToString();
        }
        Assert.NotEqual(Colored(before), Colored(shining));
        Assert.Equal(Colored(before), Colored(after));
    }

    [Theory]
    [InlineData(100, 30)]
    [InlineData(60, 7)]
    public void FinishedIntroShowsLogoWithoutVersion(int width, int height)
    {
        var version = VersionLabel.ForAssembly(typeof(HyperspaceScene).Assembly);
        var frame = TuiLayoutTests.Render(new HyperspaceScene().Frame(width, height, 6.8), width);
        Assert.DoesNotContain(version, frame);
        var rows = frame.Replace("\r", "").Split('\n').Where(row => !string.IsNullOrWhiteSpace(row)).ToArray();
        Assert.Equal(width >= MandoCodeLogo.Lines.Max(line => line.Length) + 4 ? MandoCodeLogo.Lines.Length + 1 : 2, rows.Length);
        Assert.DoesNotContain("LOCKED IN", frame);
        Assert.Contains("PRESS ANY KEY TO SKIP", frame);
    }

    private sealed class Viewport : ITerminalViewport
    {
        public int Width { get; set; } = 80;
        public int Height { get; set; } = 24;
        public event Action? OnResized { add { } remove { } }
    }
    private static ServiceProvider Services()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddRazorConsoleServices();
        services.AddSingleton<ITerminalViewport>(new Viewport());
        services.AddSingleton<AnimationFrameStore>();
        services.Insert(0, ServiceDescriptor.Singleton<RazorConsole.Core.Abstractions.Rendering.ITranslationMiddleware, MandoCode.Translators.AnimationFrameTranslator>());
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task AnyKeyCompletesOnceAndDisposalStopsFrameUpdates()
    {
        await using var services = Services();
        HyperspaceAnimation animation = null!;
        var completed = 0;
        await using var renderer = await WidgetRendererHarness.MountAsync<AnimationHost>(services, new()
        {
            ["Capture"] = (Action<HyperspaceAnimation>)(c => animation = c),
            ["Complete"] = (Action)(() => completed++), ["Duration"] = TimeSpan.FromSeconds(20)
        });
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var skip = typeof(HyperspaceAnimation).GetMethod("Skip", flags)!;
            await (Task)skip.Invoke(animation, [new KeyboardEventArgs { Key = "x" }])!;
            await (Task)skip.Invoke(animation, [new KeyboardEventArgs { Key = "Enter" }])!;
            Assert.Equal(1, completed);
            animation.Dispose();
        });
        var field = typeof(HyperspaceAnimation).GetField("_frame", flags)!;
        var frame = await renderer.Dispatcher.InvokeAsync(() => field.GetValue(animation));
        var id = (string)typeof(HyperspaceAnimation).GetField("_frameId", flags)!.GetValue(animation)!;
        Assert.Null(services.GetRequiredService<AnimationFrameStore>().Find(id));
        await Task.Delay(100);
        Assert.Same(frame, await renderer.Dispatcher.InvokeAsync(() => field.GetValue(animation)));
        Assert.Equal(1, completed);
    }

    [Fact]
    public async Task AnimationAdvancesAndCompletesAutomatically()
    {
        await using var services = Services();
        HyperspaceAnimation animation = null!;
        var completed = 0;
        await using var renderer = await WidgetRendererHarness.MountAsync<AnimationHost>(services, new()
        {
            ["Capture"] = (Action<HyperspaceAnimation>)(c => animation = c),
            ["Complete"] = (Action)(() => completed++), ["Duration"] = TimeSpan.FromMilliseconds(180)
        });
        var field = typeof(HyperspaceAnimation).GetField("_frame", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var initial = await renderer.Dispatcher.InvokeAsync(() => field.GetValue(animation));
        var idField = typeof(HyperspaceAnimation).GetField("_frameId", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var firstId = (string)(await renderer.Dispatcher.InvokeAsync(() => idField.GetValue(animation)))!;
        await renderer.WaitUntilAsync(() => !ReferenceEquals(initial, field.GetValue(animation)));
        var nextId = (string)(await renderer.Dispatcher.InvokeAsync(() => idField.GetValue(animation)))!;
        Assert.NotEqual(firstId, nextId);
        Assert.Null(services.GetRequiredService<AnimationFrameStore>().Find(firstId));
        await renderer.WaitUntilAsync(() => completed == 1);
        Assert.Equal(1, completed);
    }

    [Fact]
    public async Task WorkspaceDoesNotMountUntilTheIntroFinishes()
    {
        await using var services = Acp.AcpTestHost.Services(configure: s => s.AddSingleton(new StartupIntroState(true)));
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<MandoCodeRoot>();
            Assert.Contains("startup-intro-", root.ToHtmlString());
            Assert.Empty(services.GetRequiredService<WorkspaceRegistry>().Active.Panes);
        });
    }

    public sealed class AnimationHost : ComponentBase
    {
        [Parameter] public Action<HyperspaceAnimation> Capture { get; set; } = default!;
        [Parameter] public Action Complete { get; set; } = default!;
        [Parameter] public TimeSpan Duration { get; set; }
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<HyperspaceAnimation>(0);
            b.AddAttribute(1, "Width", 60); b.AddAttribute(2, "Height", 16);
            b.AddAttribute(3, "Duration", Duration);
            b.AddAttribute(4, "OnComplete", EventCallback.Factory.Create(this, Complete));
            b.AddComponentReferenceCapture(5, c => Capture((HyperspaceAnimation)c));
            b.CloseComponent();
        }
    }
}
