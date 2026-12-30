using MandoCode.Services;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;

namespace MandoCode.Translators;

/// <summary>
/// A finished transcript block. It measures and paints like the SpectreWidget it replaces, but takes its
/// wrapped lines from <see cref="TranscriptMeasureCache"/>, so an unchanged block costs almost nothing per frame.
/// </summary>
/// <remarks>
/// The cache keeps the block's own lines; dimming for an unselected pane is applied while painting, so
/// selecting another pane never invalidates them.
/// </remarks>
internal sealed class CachedTranscriptWidget(VNode node, TranscriptMeasureCache.Block block, AgentPane? pane)
    : Widget(node.ID, node.Key, node.Attributes)
{
    // The width the lines were measured at. Bounds are only as wide as the widest line, so painting
    // at Bounds.Width would wrap the block differently from its measured height.
    private int _measuredWidth;

    protected override LayoutSize MeasureCore(LayoutContext context, BoxConstraints constraints)
    {
        if (constraints.MaxWidth == 0 || constraints.MaxHeight == 0) return constraints.Constrain(LayoutSize.Empty);
        _measuredWidth = PaneColors.ContentWidth(pane, constraints.MaxWidth);
        var lines = block.Measure(context, _measuredWidth, constraints.MaxHeight);
        return constraints.Constrain(new LayoutSize(Math.Min(lines.Widest, constraints.MaxWidth), Math.Min(lines.Height, constraints.MaxHeight)));
    }

    protected override void ArrangeCore(LayoutContext context, LayoutRect bounds)
    {
    }

    protected override void PaintCore(PaintContext context)
    {
        if (Bounds.IsEmpty) return;
        var lines = block.Paint(Math.Max(_measuredWidth, PaneColors.ContentWidth(pane, Bounds.Width)), Bounds.Height);
        var muted = PaneColors.Muted(pane);
        var rows = Math.Min(Bounds.Height, lines.Height);
        for (var row = 0; row < rows; row++)
        {
            IEnumerable<Spectre.Console.Rendering.Segment> segments = lines.Rows[row];
            if (muted) segments = segments.Select(PaneColors.Mute);
            context.Canvas.WriteSegments(Bounds.X, Bounds.Y + row, segments, Bounds.Width);
        }
    }
}
