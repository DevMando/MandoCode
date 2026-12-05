using RazorConsole.Core.Input;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace MandoCode.Services;

/// <summary>Fixed artwork rows: clip at cell boundaries, never wrap or parse markup.</summary>
public sealed class AsciiArtRenderable(IReadOnlyList<string> lines) : IRenderable
{
    private readonly string[] _lines = lines.ToArray();
    private readonly int _width = lines.Select(TextSelectionState.CellWidth).DefaultIfEmpty().Max();
    public Measurement Measure(RenderOptions options, int maxWidth)
    {
        var width = Math.Max(0, Math.Min(_width, maxWidth));
        return new Measurement(width, width);
    }
    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        var limit = Math.Max(0, Math.Min(maxWidth, options.ConsoleSize.Width));
        for (var row = 0; row < _lines.Length; row++)
        {
            var column = 0;
            foreach (var rune in _lines[row].EnumerateRunes())
            {
                var text = rune.ToString();
                var cells = TextSelectionState.CellWidth(text);
                if (column + cells > limit) break;
                yield return new Segment(text, new Style(MandoCodePalette.Gradient(column, _width)));
                column += cells;
            }
            if (row < _lines.Length - 1) yield return Segment.LineBreak;
        }
    }
}
