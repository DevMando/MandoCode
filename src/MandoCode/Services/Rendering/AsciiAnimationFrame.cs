using Spectre.Console;
using Spectre.Console.Rendering;

namespace MandoCode.Services;

/// <summary>A fixed-size animation frame. The renderer clips and positions it; it never controls the terminal.</summary>
public sealed class AsciiAnimationFrame(int width, int height, char[] cells, byte[] shades, int gradientLeft = 0, int? gradientWidth = null) : IRenderable
{
    private static readonly Style[] Palette =
        [Style.Plain, new(new Color(0, 105, 89)), new(new Color(0, 200, 255))];
    public int Width => width;
    public int Height => height;
    public Measurement Measure(RenderOptions options, int maxWidth) => new(Math.Max(0, Math.Min(width, maxWidth)), Math.Max(0, Math.Min(width, maxWidth)));
    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        var columns = Math.Max(0, Math.Min(width, Math.Min(maxWidth, options.ConsoleSize.Width)));
        var rows = height;
        for (var y = 0; y < rows; y++)
        {
            var x = 0;
            while (x < columns)
            {
                var start = x; var shade = shades[y * width + x];
                if (shade >= 3)
                {
                    var color = MandoCodePalette.Gradient(x - gradientLeft, gradientWidth ?? width);
                    var highlight = shade == 4 ? 0.95 : shade == 5 ? 0.48 : 0;
                    if (highlight > 0)
                        color = new Color((byte)(color.R + (240 - color.R) * highlight),
                            (byte)(color.G + (255 - color.G) * highlight), (byte)(color.B + (255 - color.B) * highlight));
                    yield return new Segment(cells[y * width + x].ToString(), new Style(color));
                    x++;
                }
                else
                {
                    while (x < columns && shades[y * width + x] == shade) x++;
                    yield return new Segment(new string(cells, y * width + start, x - start), Palette[shade]);
                }
            }
            if (y < rows - 1) yield return Segment.LineBreak;
        }
    }
}
