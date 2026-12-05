namespace MandoCode.Services;

public sealed class HyperspaceScene
{
    private readonly (double X, double Y, double Z, double Speed)[] stars;
    public HyperspaceScene()
    {
        var random = new Random(42);
        stars = Enumerable.Range(0, 210).Select(_ =>
            (random.NextDouble() * 2 - 1, random.NextDouble() * 2 - 1,
             random.NextDouble(), 0.15 + random.NextDouble() * 0.25)).ToArray();
    }
    public AsciiAnimationFrame Frame(int width, int height, double time)
    {
        width = Math.Clamp(width, 1, 500);
        height = Math.Clamp(height, 1, 200);
        var cells = new char[width * height];
        Array.Fill(cells, ' ');
        var shades = new byte[cells.Length];
        var cx = (width - 1) / 2.0;
        var cy = (height - 4) / 2.0;
        var reveal = Math.Clamp((time - 2.65) / 1.65, 0, 1);
        var velocity = 0.16 * time + 0.065 * time * time;
        if (reveal < 1)
        foreach (var star in stars)
        {
            var z = 0.09 + ((star.Z - velocity * star.Speed) % 1 + 1) % 1;
            var x = cx + star.X / z * width * 0.18;
            var y = cy + star.Y / z * height * 0.18;
            var trail = Math.Clamp((int)((0.4 + time * time * 0.55) / z), 1, 17);
            var dx = x - cx; var dy = y - cy;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            for (var i = trail; i >= 0; i--)
            {
                var px = (int)Math.Round(x - dx / Math.Max(1, distance) * i);
                var py = (int)Math.Round(y - dy / Math.Max(1, distance) * i);
                if (px < 0 || px >= width || py < 1 || py >= height - 3) continue;
                var hash = (px * 17 + py * 29) % 100 / 100.0;
                if (hash < reveal) continue;
                var glyph = trail <= 2 ? '.' : Math.Abs(dx) > Math.Abs(dy) * 2 ? '-' : Math.Abs(dy) > Math.Abs(dx) ? '|' : dx * dy > 0 ? '\\' : '/';
                var at = py * width + px;
                cells[at] = i == 0 ? (z < 0.25 ? '*' : '+') : glyph;
                shades[at] = (byte)(i == 0 ? 2 : 1);
            }
        }
        var logo = width >= MandoCodeLogo.Lines.Max(l => l.Length) + 4 ? MandoCodeLogo.Lines : new[] { "M A N D O C O D E" };
        var logoWidth = logo.Max(l => l.Length);
        var left = (width - logoWidth) / 2;
        var shineProgress = (time - 4.4) / 1.65;
        var shineCenter = -12 + shineProgress * (logoWidth + 30);
        var top = Math.Max(1, (height - 3 - logo.Length) / 2);
        if (reveal > 0)
        for (var y = 0; y < logo.Length; y++)
        for (var x = 0; x < logo[y].Length; x++)
        {
            if (top + y >= height - 3 || left + x < 0 || left + x >= width) continue;
            var target = logo[y][x];
            if (target == ' ') continue;
            var threshold = ((x * 37 + y * 83) % 101) / 101.0;
            if (threshold > reveal) continue;
            var index = (top + y) * width + left + x;
            cells[index] = reveal - threshold < 0.12 && reveal < 1 ? "+*#"[(x + y + (int)(time * 24)) % 3] : target;
            shades[index] = (byte)(reveal - threshold < 0.12 && reveal < 1 ? 2 : 3);
            if (reveal >= 1 && shineProgress is >= 0 and <= 1)
            {
                var distance = Math.Abs(x + y * 1.4 - shineCenter);
                if (distance < 1.2) shades[index] = 4;
                else if (distance < 3.8) shades[index] = 5;
            }
        }
        Center("PRESS ANY KEY TO SKIP", height - 1, 1);
        return new AsciiAnimationFrame(width, height, cells, shades, left, logo.Max(l => l.Length));
        void Center(string text, int row, byte shade)
        {
            if (row < 0 || row >= height) return;
            var fitted = text.Length <= width - 2 ? text : text[..Math.Max(0, width - 2)];
            var start = (width - fitted.Length) / 2;
            for (var i = 0; i < fitted.Length; i++) { cells[row * width + start + i] = fitted[i]; shades[row * width + start + i] = shade; }
        }
    }
}
