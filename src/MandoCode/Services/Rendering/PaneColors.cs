using Spectre.Console;
using Spectre.Console.Rendering;
using Microsoft.Extensions.DependencyInjection;
using MandoCode.Models;

namespace MandoCode.Services;

public static class PaneColors
{
    public static bool Muted(AgentPane? pane) => pane is not null && !pane.Selected && pane.Services.GetRequiredService<MandoCodeConfig>().DimUnfocusedAgents;
    public static Color For(AgentPane? pane, Color color) => Muted(pane) && color != Color.Red && color != Color.Red1 && color != Color.Yellow ? Color.Grey62 : color;
    public static IRenderable Render(IRenderable content, AgentPane? pane, bool constrainWidth = true) => new MutedContent(content, pane, constrainWidth);

    /// <summary>The width a pane's content is laid out at when offered <paramref name="offered"/> columns.</summary>
    public static int ContentWidth(AgentPane? pane, int offered, bool constrainWidth = true)
        => constrainWidth ? Math.Max(1, Math.Min(offered, pane is null ? offered : Math.Max(1, pane.Width - 2))) : offered;

    /// <summary>A segment as an unselected pane shows it; error and warning colors remain noticeable.</summary>
    public static Segment Mute(Segment segment)
    {
        if (segment.IsLineBreak) return segment;
        var foreground = segment.Style.Foreground;
        return foreground == Color.Red || foreground == Color.Red1 || foreground == Color.Yellow
            ? segment
            : new Segment(segment.Text, new Style(Color.Grey62, Color.Default, segment.Style.Decoration));
    }

    private sealed class MutedContent(IRenderable content, AgentPane? pane, bool constrainWidth) : IRenderable
    {
        private int Width(int offered) => ContentWidth(pane, offered, constrainWidth);
        private RenderOptions Options(RenderOptions options, int width)
            => constrainWidth ? options with { ConsoleSize = new Size(width, options.ConsoleSize.Height) } : options;
        public Measurement Measure(RenderOptions options, int maxWidth)
        {
            var width = Width(maxWidth);
            return content.Measure(Options(options, width), width);
        }
        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            var width = Width(maxWidth);
            var muted = Muted(pane);
            foreach (var segment in content.Render(Options(options, width), width))
                yield return muted ? Mute(segment) : segment;
        }
    }
}
