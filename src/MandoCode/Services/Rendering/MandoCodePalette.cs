using Spectre.Console;

namespace MandoCode.Services;

/// <summary>The traditional horizontal MandoCode banner gradient.</summary>
public static class MandoCodePalette
{
    private static readonly Color[] Stops =
        [new(0, 210, 178), new(0, 200, 255), new(60, 120, 255), new(160, 80, 255), new(210, 50, 210)];
    public static Color Gradient(int column, int width)
    {
        var position = (width <= 1 ? 0 : Math.Clamp((double)column / (width - 1), 0, 1)) * (Stops.Length - 1);
        var index = Math.Min(Stops.Length - 2, (int)position);
        var fraction = position - index;
        var start = Stops[index]; var end = Stops[index + 1];
        return new Color((byte)(start.R + (end.R - start.R) * fraction),
            (byte)(start.G + (end.G - start.G) * fraction), (byte)(start.B + (end.B - start.B) * fraction));
    }
}
