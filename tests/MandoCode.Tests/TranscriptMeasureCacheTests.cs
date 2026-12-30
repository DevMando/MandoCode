using System.Reflection;
using MandoCode.Models;
using MandoCode.Services;
using Microsoft.Extensions.DependencyInjection;
using RazorConsole.Core;
using RazorConsole.Core.Layout;
using Spectre.Console;
using Spectre.Console.Rendering;
using Xunit;

namespace MandoCode.Tests;

/// <summary>Long transcripts measure only what changed: the newest blocks, the ones on screen, and after a
/// resize the remaining blocks in batches, newest first.</summary>
[Trait("Category", "Component")]
[Collection("TUI console routing")]
public sealed class TranscriptMeasureCacheTests
{
    private const int Fresh = TranscriptMeasureCache.AlwaysMeasured;
    private const int Batch = TranscriptMeasureCache.BatchSize;
    // Blocks on screen plus the overscan around them, at 40 rows of one-line blocks.
    private const int NearScreen = 40 + 2 * 20 + 2;

    [Fact]
    public async Task UnchangedHistoryIsMeasuredOnce()
    {
        await using var probe = await Probe.StartAsync(2000, width: 120);
        Assert.Equal(2000, await probe.FrameAsync());
        for (var frame = 0; frame < 3; frame++)
        {
            var measured = await probe.FrameAsync();
            // Blocks never change once added, so nothing is measured again at an unchanged width.
            Assert.Equal(0, measured);
        }
        Assert.Contains("Entry 1999:", probe.Screen);
    }

    [Fact]
    public async Task ResizeMeasuresTheNewestBlocksAtOnceAndTheRestInBatches()
    {
        await using var probe = await Probe.StartAsync(2000, width: 120);
        await probe.SettleAsync();
        probe.Resize(60);

        var frames = new List<int>();
        int measured;
        do
        {
            measured = await probe.FrameAsync();
            frames.Add(measured);
            Assert.True(frames.Count < 40, "Batches did not finish: " + string.Join(", ", frames));
        }
        while (measured > Fresh + NearScreen || frames.Count < 2);

        // No frame does the whole history: the first measures the newest and visible blocks, the next ones a batch each.
        Assert.All(frames, count => Assert.InRange(count, 0, Fresh + NearScreen + Batch));
        Assert.True(frames.Count >= (2000 - Fresh) / Batch, string.Join(", ", frames));
        Assert.Contains("Entry 1999:", probe.Screen);

        // Every block was measured at the new width: the content is as tall as a transcript that started at it.
        await using var reference = await Probe.StartAsync(2000, width: 60);
        await reference.SettleAsync();
        Assert.Equal(reference.Scroll().ContentHeight, probe.Scroll().ContentHeight);
    }

    [Fact]
    public async Task AnotherResizeDuringBatchesStartsAgainAtTheNewWidth()
    {
        await using var probe = await Probe.StartAsync(2000, width: 120);
        await probe.SettleAsync();
        probe.Resize(60);
        await probe.FrameAsync();
        await probe.FrameAsync();
        probe.Resize(30);
        await probe.SettleAsync();

        await using var reference = await Probe.StartAsync(2000, width: 30);
        await reference.SettleAsync();
        Assert.Equal(reference.Scroll().ContentHeight, probe.Scroll().ContentHeight);
        Assert.Contains("Entry 1999:", probe.Screen);
    }

    [Fact]
    public async Task AViewScrolledIntoHistoryKeepsItsTextWhileBlocksAboveAreMeasured()
    {
        await using var probe = await Probe.StartAsync(2000, width: 120);
        await probe.SettleAsync();
        await probe.ScrollToAsync(1000);
        await probe.SettleAsync();
        var top = probe.TopLine;
        Assert.StartsWith("Entry 1000:", top);

        probe.Resize(60);
        await probe.SettleAsync();

        Assert.StartsWith("Entry 1000:", probe.TopLine);
        Assert.False(probe.Scroll().Top >= probe.Scroll().ContentHeight - probe.Scroll().ViewportHeight, "The view jumped to the end.");
    }

    [Theory]
    [InlineData(20)]
    [InlineData(37)]
    [InlineData(80)]
    public void WrappedLinesMatchRazorConsolesOwnWrapping(int width)
    {
        IRenderable[] samples =
        [
            new Text("A sentence long enough to wrap across several rows of a narrow pane, then some more."),
            new Text("Averyveryverylongwordwithoutanyspacesthatmustbreakbetweencharacters" + new string('x', 60)),
            new Text("Wide cells: 漢字かなカナ 😀 🦙 mixed with ASCII text that wraps."),
            new Panel(new Text("Inside a panel, wrapped at the panel's inner width.")) { Header = new PanelHeader("Title") },
            MarkdownHtmlRenderer.BuildRenderable("### Heading\n\nA **bold** reply with `code`.\n\n- One item\n- Another item that is quite long indeed", "."),
        ];
        foreach (var sample in samples)
        {
            var lines = WrappedLines.Render(sample, width, 1000);
            var layout = new LayoutEngine().Layout(new SpectreWidget("sample", sample, renderOnce: true), new BoxConstraints(0, width, 0, 1000));
            Assert.Equal(layout.Size.Height, lines.Height);
            Assert.Equal(Text(layout.PaintToRenderable(), width), lines.Rows.Select(row => Plain(string.Concat(row.Select(s => s.Text)))).ToArray());
        }
    }

    // Compare wrapping only. Depending on the platform, the painted canvas can keep styles as SGR codes in its
    // text even on a console without ANSI support, so they are removed from both sides.
    private static string Plain(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\u001b\\[[0-9;]*m", "").TrimEnd();

    private static string[] Text(IRenderable renderable, int width)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer), Ansi = AnsiSupport.No });
        console.Profile.Width = width;
        console.Write(renderable);
        return writer.ToString().Replace("\r", "").TrimEnd('\n').Split('\n').Select(Plain).ToArray();
    }

    /// <summary>A mounted conversation whose frames are laid out and painted on demand, as the frame loop does.</summary>
    private sealed class Probe : IAsyncDisposable
    {
        private readonly ServiceProvider _services;
        private readonly WidgetRendererHarness _renderer;
        private readonly LiveTranscriptTests.Host _host;
        private readonly object _monitor;
        private readonly int[] _calls;
        private object? _snapshot;
        private int _width;

        private Probe(ServiceProvider services, WidgetRendererHarness renderer, LiveTranscriptTests.Host host, object monitor, int[] calls, int width)
            => (_services, _renderer, _host, _monitor, _calls, _width) = (services, renderer, host, monitor, calls, width);

        public string Screen { get; private set; } = "";
        public string TopLine => Screen.Split('\n')[0].Trim();

        public static async Task<Probe> StartAsync(int entries, int width)
        {
            var registrations = new ServiceCollection().AddLogging();
            registrations.AddRazorConsoleServices();
            Program.RegisterAgentServices(registrations, new MandoCodeConfig { AllowPersistence = false }, Path.GetTempPath());
            var monitorType = typeof(ConsoleAppOptions).Assembly.GetType("RazorConsole.Core.Rendering.TerminalMonitor", true)!;
            var monitor = Activator.CreateInstance(monitorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [width, 40], null)!;
            registrations.AddSingleton(monitorType, monitor);
            var services = registrations.BuildServiceProvider();
            var session = services.GetRequiredService<AgentWorkspace>().Add().Session;
            var calls = new int[1];
            // 70 cells: one row in the test pane's 78 columns, two at 60 (58) and three at 30 (28), so every
            // resize changes every block's height.
            for (var i = 0; i < entries; i++)
                session.Append(new Counting(new Text($"Entry {i}: " + new string('x', 70 - $"Entry {i}: ".Length)), calls));
            LiveTranscriptTests.Host host = null!;
            var renderer = await WidgetRendererHarness.MountAsync<LiveTranscriptTests.Host>(services,
                new() { ["Session"] = session, ["Ready"] = (Action<LiveTranscriptTests.Host>)(h => host = h) });
            return new Probe(services, renderer, host, monitor, calls, width);
        }

        /// <summary>Lays out and paints one frame after a render, as a streamed token causes; returns the blocks measured.</summary>
        public Task<int> FrameAsync() => _renderer.Dispatcher.InvokeAsync(() =>
        {
            _host.Refresh();
            return Paint();
        });

        public async Task SettleAsync()
        {
            for (var frame = 0; frame < 40; frame++)
                if (await FrameAsync() <= Fresh + NearScreen && frame > 0) return;
            throw new Xunit.Sdk.XunitException("Measurement did not settle.");
        }

        public Task ScrollToAsync(int entry) => _renderer.Dispatcher.InvokeAsync(() =>
        {
            _host.View.Scroll("Home");
            _host.View.ScrollBy(entry);
        });

        public void Resize(int width)
        {
            _width = width;
            _monitor.GetType().GetMethod("Resize", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_monitor, [width, 40]);
        }

        public ScrollLayoutInfo Scroll() => WidgetRendererHarness.ScrollOf(_services, _snapshot!)!;

        private int Paint()
        {
            _calls[0] = 0;
            _snapshot = _renderer.Snapshot();
            var renderable = WidgetRendererHarness.Paint(_snapshot);
            using var writer = new StringWriter();
            var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer), Ansi = AnsiSupport.No });
            console.Profile.Width = _width;
            console.Profile.Height = 40;
            console.Write(renderable);
            Screen = writer.ToString().Replace("\r", "");
            return _calls[0];
        }

        public async ValueTask DisposeAsync()
        {
            await _renderer.DisposeAsync();
            await _services.DisposeAsync();
        }
    }

    private sealed class Counting(IRenderable inner, int[] calls) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => inner.Measure(options, maxWidth);
        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            Interlocked.Increment(ref calls[0]);
            return inner.Render(options, maxWidth);
        }
    }
}
