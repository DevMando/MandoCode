using Spectre.Console;

namespace MandoCode.Services;

/// <summary>
/// Bridges the imperative <see cref="DiffApprovalHandler"/> approval menus to the VDOM
/// <c>ApprovalSelect</c> component hosted by <c>App.razor</c>. The handler calls
/// <see cref="RequestAsync"/> with its option set and awaits the user's choice; App.razor
/// reads <see cref="IsActive"/>/<see cref="Options"/> to render the menu and calls
/// <see cref="Submit"/> with the chosen option's text when the user presses Enter.
///
/// Mirrors <see cref="InstructionPromptCoordinator"/>, and exists for the same reason: to
/// stop routing approval menus through Spectre's blocking <c>SelectionPrompt</c>. Spectre's
/// <c>Console.ReadKey</c> races RazorConsole's keyboard pump (KeyboardEventManager polls
/// KeyAvailable every 50ms and reads unconditionally), which intermittently swallows the
/// arrow/Enter keys the prompt is waiting for. When that race is lost the prompt — and the
/// whole turn — hangs with the spinner already stopped: a silent freeze. The plan-approval
/// menu was migrated to the VDOM <c>ApprovalSelect</c> for exactly this, but the
/// diff / command / delete / MCP menus were not, which is the freeze that surfaces a few
/// steps into a plan once the model starts writing files.
/// </summary>
public sealed class ApprovalSelectCoordinator
{
    /// <summary>A selectable entry: display text plus its palette color.</summary>
    public sealed record Option(string Text, Color Color);

    /// <summary>One line of the scrollable preview shown above the menu: plain text (never parsed
    /// as markup) with its color and decoration.</summary>
    public sealed record PreviewLine(string Text, Color Color, Decoration Decoration = Decoration.None);

    private TaskCompletionSource<string>? _tcs;
    private readonly object _gate = new();

    public bool IsActive { get; private set; }
    public Acp.AcpSessionPickerState? SessionPicker { get; private set; }
    public IReadOnlyList<Option> Options { get; private set; } = Array.Empty<Option>();

    /// <summary>What the menu is deciding on, when it's too long to print above the menu — a long
    /// diff. Empty when the details were printed to scrollback instead.</summary>
    public IReadOnlyList<PreviewLine> Preview { get; private set; } = Array.Empty<PreviewLine>();

    /// <summary>Title for <see cref="Preview"/>.</summary>
    public string? PreviewTitle { get; private set; }

    /// <summary>What to tell a user who is looking elsewhere; null for menus the user opened themselves.</summary>
    public string? Attention { get; private set; }

    /// <summary>
    /// Fires when <see cref="IsActive"/> changes so App.razor can re-render.
    /// </summary>
    public event Action? StateChanged;

    /// <summary>
    /// True while the open menu is one Escape may dismiss (see <see cref="RequestAsync"/>'s <c>cancelOnEscape</c>).
    /// Menus that do not opt in ignore Escape, as before.
    /// </summary>
    public bool CancelOnEscape { get; private set; }

    /// <summary>Where typing moves the cursor, so that Enter after a typed message cannot approve.
    /// Null for menus that approve nothing.</summary>
    public int? TypingIndex { get; private set; }

    /// <summary>The entry the cursor starts on (a menu that shows a current value starts on it).</summary>
    public int InitialIndex { get; private set; }

    /// <param name="cancelOnEscape">When true, Escape closes the menu and the awaiter gets <see cref="Cancelled"/>.</param>
    /// <param name="initialIndex">The entry the cursor starts on; out-of-range values fall back to the first entry.</param>
    /// <param name="attention">Notification text for a request the user did not start, such as a tool approval.</param>
    /// <param name="typingIndex">A non-approving entry the cursor moves to when the user starts typing.</param>
    public Task<string> RequestAsync(
        IReadOnlyList<Option> options,
        IReadOnlyList<PreviewLine>? preview = null,
        string? previewTitle = null,
        bool cancelOnEscape = false,
        int initialIndex = 0,
        Acp.AcpSessionPickerState? sessionPicker = null,
        string? attention = null,
        int? typingIndex = null)
    {
        TaskCompletionSource<string> tcs;
        lock (_gate)
        {
            // Last writer wins. ApprovalPromptGate already serializes approvals so a
            // second concurrent request shouldn't arrive, but this keeps state consistent
            // (and the abandoned awaiter unblocked) if one ever does.
            _tcs?.TrySetResult(string.Empty);

            tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _tcs = tcs;
            Options = options;
            SessionPicker = sessionPicker;
            Preview = preview ?? Array.Empty<PreviewLine>();
            PreviewTitle = previewTitle;
            CancelOnEscape = cancelOnEscape;
            InitialIndex = initialIndex >= 0 && initialIndex < options.Count ? initialIndex : 0;
            Attention = attention;
            TypingIndex = typingIndex;
            IsActive = true;
        }

        StateChanged?.Invoke();
        return tcs.Task;
    }

    public void Submit(string value)
    {
        TaskCompletionSource<string>? tcs;
        lock (_gate)
        {
            tcs = _tcs;
            _tcs = null;
            IsActive = false;
            Options = Array.Empty<Option>();
            Preview = Array.Empty<PreviewLine>();
            PreviewTitle = null;
            SessionPicker = null;
            CancelOnEscape = false;
            InitialIndex = 0;
            Attention = null;
            TypingIndex = null;
        }

        StateChanged?.Invoke();
        tcs?.TrySetResult(value);
    }

    /// <summary>What a request resolves to when the menu was dismissed instead of answered.</summary>
    public const string Cancelled = "";

    /// <summary>Dismisses the open menu: the awaiter gets <see cref="Cancelled"/>. Does nothing when no menu is open.</summary>
    public void Cancel()
    {
        bool active;
        lock (_gate) active = _tcs is not null;
        if (active)
            Submit(Cancelled);
    }
}
