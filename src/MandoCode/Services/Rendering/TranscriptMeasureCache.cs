using System.Runtime.CompilerServices;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace MandoCode.Services;

/// <summary>
/// Remembers how finished transcript blocks wrap, so a long conversation is not re-measured on every frame.
/// </summary>
/// <remarks>
/// RazorConsole measures every child of a scroll container on each layout pass to learn the content height,
/// including the blocks scrolled far out of view. A block's content never changes once it is in the
/// transcript (<see cref="TuiEntry"/> is append-only), so its wrapped lines at a width can be reused.
/// <list type="bullet">
/// <item>Every block reuses its lines while the width is unchanged.</item>
/// <item>When the width changes, the newest <see cref="AlwaysMeasured"/> blocks and those on screen in the
/// previous frame (with some overscan) are measured at once: recent output and whatever the user is reading
/// are exact in the first frame.</item>
/// <item>After a width change, an older block keeps reporting its previous height until its turn: each
/// pass re-measures the <see cref="BatchSize"/> newest blocks still waiting, so a resize costs a few short
/// frames rather than one long one. A further resize simply makes the waiting set start again from the
/// newest blocks at the new width; the work left over from the previous width is never done.</item>
/// </list>
/// Layout runs on RazorConsole's frame thread; all state is guarded by one lock.
/// </remarks>
public sealed class TranscriptMeasureCache(IVNodeLayoutAccessor? layouts = null)
{
    public const int AlwaysMeasured = 100;
    public const int BatchSize = 200;
    // Blocks this close to the ones on screen are measured too, so a small scroll never shows a stale one.
    private const int Overscan = 20;

    private readonly object _sync = new();
    private readonly ConditionalWeakTable<IRenderable, WrappedLines> _lines = new();
    private readonly ConditionalWeakTable<IReadOnlyList<TuiEntry>, Dictionary<long, int>> _indexes = new();
    private readonly ConditionalWeakTable<TuiSession, SessionState> _sessions = new();
    private LayoutContext? _pass;
    private bool _pendingRaised;

    /// <summary>Raised during layout when some blocks reported a previous height and need another frame.</summary>
    public event Action<TuiSession>? MeasurementPending;

    /// <summary>
    /// Raised during layout, before the scroll container applies its offset, when re-measuring blocks above
    /// the ones on screen changed their height by a number of rows. A view scrolled into its history moves by
    /// the same amount so the text being read stays where it is.
    /// </summary>
    public event Action<TuiSession, int>? HeightChangedAbove;

    /// <summary>The position of a block in its session (0 is the oldest), or null when it is not a transcript block.</summary>
    public (int Index, int Count)? Position(TuiSession session, long entryId)
    {
        var entries = session.Snapshot().Entries;
        lock (_sync)
        {
            var index = _indexes.GetValue(entries, Build);
            return index.TryGetValue(entryId, out var position) ? (position, entries.Count) : null;
        }

        static Dictionary<long, int> Build(IReadOnlyList<TuiEntry> list)
        {
            var map = new Dictionary<long, int>(list.Count);
            for (var i = 0; i < list.Count; i++) map[list[i].Id] = i;
            return map;
        }
    }

    internal Block Track(TuiSession session, int index, int count, string vnodeId, IRenderable content)
        => new(this, session, index, count, vnodeId, content);

    /// <summary>A transcript block's view of the cache for one translation.</summary>
    internal sealed class Block(TranscriptMeasureCache cache, TuiSession session, int index, int count, string vnodeId, IRenderable content)
    {
        /// <summary>Lines at <paramref name="width"/>, measuring now when this block may be measured in this pass;
        /// otherwise the lines from the last width, which the caller treats as a height only.</summary>
        public WrappedLines Measure(LayoutContext pass, int width, int height)
            => cache.Measure(pass, this, width, height);

        /// <summary>Lines to paint at exactly <paramref name="width"/>: a block scrolled into view by a repaint that
        /// did not lay out again is rendered here rather than painted from another width.</summary>
        public WrappedLines Paint(int width, int height) => cache.Paint(this, width, height);

        internal TuiSession Session => session;
        internal int Index => index;
        internal int Count => count;
        internal string VNodeId => vnodeId;
        internal IRenderable Content => content;
    }

    private WrappedLines Measure(LayoutContext pass, Block block, int width, int height)
    {
        Action<TuiSession, int>? moved = null;
        var delta = 0;
        WrappedLines result;
        lock (_sync)
        {
            BeginPass(pass);
            var state = _sessions.GetValue(block.Session, _ => new SessionState());
            var visible = IsVisible(block.VNodeId);
            if (visible) state.NoteVisible(block.Index);

            var lines = _lines.TryGetValue(block.Content, out var cached) ? cached : null;
            if (lines is not null && lines.Width == width && lines.Covers(height)) return lines;

            var measureNow = lines is null
                || block.Count - 1 - block.Index < AlwaysMeasured
                || visible
                || state.NearVisible(block.Index)
                || block.Index >= state.Threshold;
            if (!measureNow)
            {
                // Report the previous height and wait for a batch.
                state.Pending.Add(block.Index);
                RaisePending(block.Session);
                return lines!;
            }

            result = WrappedLines.Render(block.Content, width, height);
            _lines.AddOrUpdate(block.Content, result);
            if (lines is not null && result.Height != lines.Height && state.IsAboveVisible(block.Index))
            {
                delta = result.Height - lines.Height;
                moved = HeightChangedAbove;
            }
        }

        moved?.Invoke(block.Session, delta);
        return result;
    }

    private WrappedLines Paint(Block block, int width, int height)
    {
        lock (_sync)
        {
            if (_lines.TryGetValue(block.Content, out var lines) && lines.Width == width && lines.Covers(height)) return lines;
            var painted = WrappedLines.Render(block.Content, width, height);
            _lines.AddOrUpdate(block.Content, painted);
            // Its height may differ from the one it was laid out with; the next frame lays it out again.
            RaisePending(block.Session);
            return painted;
        }
    }

    // Called under _sync. A layout pass has its own LayoutContext; the first block of a new pass closes the previous one.
    private void BeginPass(LayoutContext pass)
    {
        if (ReferenceEquals(_pass, pass)) return;
        _pass = pass;
        _pendingRaised = false;
        foreach (var (_, state) in _sessions) state.Close();
    }

    private void RaisePending(TuiSession session)
    {
        if (_pendingRaised) return;
        _pendingRaised = true;
        // Raised outside the measure that caused it would be nicer, but handlers only post work to their
        // dispatcher, so calling them under the lock is safe and keeps the once-per-pass guarantee simple.
        MeasurementPending?.Invoke(session);
    }

    private bool IsVisible(string vnodeId)
        => layouts?.GetLayoutByVNodeIdOrDefault(vnodeId) is { Height: > 0 } info
            && (info.VisibleBounds is not { } bounds || !bounds.IsEmpty);

    private sealed class SessionState
    {
        public int Threshold = int.MaxValue;
        public readonly List<int> Pending = [];
        private int _firstVisible = int.MaxValue, _lastVisible = -1;
        private int _nextFirstVisible = int.MaxValue, _nextLastVisible = -1;

        public void NoteVisible(int index)
        {
            _nextFirstVisible = Math.Min(_nextFirstVisible, index);
            _nextLastVisible = Math.Max(_nextLastVisible, index);
        }

        public bool NearVisible(int index) => _lastVisible >= 0 && index >= _firstVisible - Overscan && index <= _lastVisible + Overscan;

        public bool IsAboveVisible(int index) => _lastVisible >= 0 && index < _firstVisible;

        /// <summary>Ends a pass: the next one re-measures the newest <see cref="BatchSize"/> blocks still waiting.</summary>
        public void Close()
        {
            if (Pending.Count == 0)
            {
                Threshold = int.MaxValue;
            }
            else
            {
                Pending.Sort();
                Threshold = Pending[Math.Max(0, Pending.Count - BatchSize)];
                Pending.Clear();
            }

            if (_nextLastVisible >= 0)
            {
                (_firstVisible, _lastVisible) = (_nextFirstVisible, _nextLastVisible);
            }
            (_nextFirstVisible, _nextLastVisible) = (int.MaxValue, -1);
        }
    }
}

/// <summary>A renderable's lines wrapped to one width, the way RazorConsole's SpectreWidget wraps them.</summary>
public sealed class WrappedLines
{
    private WrappedLines(int width, int renderHeight, IReadOnlyList<Segment[]> rows, int widest)
    {
        Width = width;
        RenderHeight = renderHeight;
        Rows = rows;
        Widest = widest;
    }

    public int Width { get; }
    /// <summary>The height the content was cut at; content that ended first fits any height.</summary>
    public int RenderHeight { get; }
    public IReadOnlyList<Segment[]> Rows { get; }
    public int Height => Rows.Count;
    public int Widest { get; }

    public bool Covers(int height) => height <= RenderHeight || Rows.Count < RenderHeight;

    // The console only supplies capabilities for RenderOptions, which renderables read but never change.
    private static readonly Lazy<IReadOnlyCapabilities> Capabilities = new(() => AnsiConsole.Create(new AnsiConsoleSettings
    {
        Ansi = AnsiSupport.No,
        ColorSystem = ColorSystemSupport.NoColors,
        Out = new AnsiConsoleOutput(TextWriter.Null),
    }).Profile.Capabilities);

    public static WrappedLines Render(IRenderable content, int width, int height)
    {
        if (width <= 0 || height <= 0) return new(width, height, [], 0);
        var options = new RenderOptions(Capabilities.Value, new Size(width, Math.Max(1, height)));
        var rows = new List<Segment[]>();
        var current = new List<Segment>();
        var widest = 0;
        foreach (var line in Segment.SplitLines(content.Render(options, width)))
        {
            var cells = 0;
            foreach (var segment in line)
            {
                if (string.IsNullOrEmpty(segment.Text)) { current.Add(segment); continue; }
                var segmentCells = RazorConsole.Core.Input.TextSelectionState.CellWidth(segment.Text);
                if (cells + segmentCells <= width) { current.Add(segment); cells += segmentCells; continue; }
                // Wider than the remaining row: break it between characters, as the terminal grid needs.
                foreach (var rune in segment.Text.EnumerateRunes())
                {
                    var text = rune.ToString();
                    var runeCells = Math.Max(1, RazorConsole.Core.Input.TextSelectionState.CellWidth(text));
                    if (cells > 0 && cells + runeCells > width)
                    {
                        widest = Math.Max(widest, cells);
                        if (!Add()) return Done();
                        cells = 0;
                    }
                    current.Add(new Segment(text, segment.Style, segment.Link));
                    cells += runeCells;
                }
            }
            widest = Math.Max(widest, cells);
            if (!Add()) return Done();
        }
        return Done();

        bool Add()
        {
            rows.Add([.. current]);
            current.Clear();
            return rows.Count < height;
        }
        WrappedLines Done() => new(width, height, rows, Math.Min(width, widest));
    }
}
