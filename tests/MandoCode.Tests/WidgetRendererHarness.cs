using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using RazorConsole.Core;
using RazorConsole.Core.Vdom;

namespace MandoCode.Tests;

/// <summary>One boundary for RazorConsole's internal renderer API. Product assertions
/// should inspect the rendered tree rather than repeat renderer reflection.</summary>
internal sealed class WidgetRendererHarness : IAsyncDisposable
{
    private readonly object _renderer;
    private readonly Type _type;
    private WidgetRendererHarness(IServiceProvider services)
    {
        _type = typeof(RazorConsole.Core.Focus.FocusManager).Assembly.GetType("RazorConsole.Core.Rendering.ConsoleRenderer", throwOnError: true)!;
        _renderer = ActivatorUtilities.CreateInstance(services, _type);
        Dispatcher = (Dispatcher)_type.GetProperty("Dispatcher")!.GetValue(_renderer)!;
    }

    public Dispatcher Dispatcher { get; }

    public static async Task<WidgetRendererHarness> MountAsync<T>(IServiceProvider services, Dictionary<string, object?> parameters) where T : IComponent
    {
        var harness = new WidgetRendererHarness(services);
        try
        {
            var mount = harness._type.GetMethods().Single(method => method.Name == "MountComponentAsync" && method.IsGenericMethodDefinition);
            await (Task)mount.MakeGenericMethod(typeof(T)).Invoke(harness._renderer, [ParameterView.FromDictionary(parameters), CancellationToken.None])!;
            return harness;
        }
        catch
        {
            await harness.DisposeAsync();
            throw;
        }
    }

    public object Snapshot() => _type.GetMethod("RefreshSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_renderer, null)!;
    public static VNode Root(object snapshot) => (VNode)snapshot.GetType().GetProperty("Root")!.GetValue(snapshot)!;

    /// <summary>Hands a render to the focus manager, as the renderer does inside each render batch.
    /// Tests that build their own renderer use it to register a snapshot's focus targets.</summary>
    public static void DeliverRender(RazorConsole.Core.Focus.FocusManager focus, object snapshot)
        => typeof(RazorConsole.Core.Focus.FocusManager).GetInterfaces().Single(i => i.Name == "IRenderTracker")
            .GetMethod("OnRender")!.Invoke(focus, [snapshot]);

    /// <summary>Paints a snapshot's frame. Painting lays the frame out, which also publishes its layout
    /// (and scroll positions) to <see cref="IVNodeLayoutAccessor"/>, as a real frame does.</summary>
    public static Spectre.Console.Rendering.IRenderable Paint(object snapshot)
    {
        var source = snapshot.GetType().GetProperty("Source")!.GetValue(snapshot)!;
        var canvas = (RazorConsole.Core.Layout.TerminalCanvas)source.GetType().GetMethod("Paint")!.Invoke(source, null)!;
        return canvas.ToRenderable();
    }

    /// <summary>The scroll state of the container with <paramref name="scrollId"/>, as of the last painted frame.</summary>
    public static RazorConsole.Core.Layout.ScrollLayoutInfo? ScrollOf(IServiceProvider services, object snapshot, string? scrollId = null)
    {
        // A scroll made while a frame is laid out (a ScrollController listener reacting to new metrics)
        // shows in the next frame, which the engine paints for it; paint that frame too.
        Paint(snapshot);
        Paint(snapshot);
        var root = Root(snapshot);
        var node = Flatten(root).First(n => n.Attributes.TryGetValue("data-scroll-id", out var id) && (scrollId is null || id == scrollId));
        return services.GetRequiredService<IVNodeLayoutAccessor>().GetLayoutByVNodeIdOrDefault(node.ID)?.Scroll;
    }
    public static IEnumerable<VNode> Flatten(VNode node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var descendant in Flatten(child)) yield return descendant;
    }

    public async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!await Dispatcher.InvokeAsync(condition))
            await Task.Delay(10, timeout.Token);
    }

    public ValueTask DisposeAsync() => ((IAsyncDisposable)_renderer).DisposeAsync();
}
