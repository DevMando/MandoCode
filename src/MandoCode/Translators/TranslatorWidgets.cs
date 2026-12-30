using RazorConsole.Core.Layout;
using RazorConsole.Core.Rendering.ComponentMarkup;
using RazorConsole.Core.Vdom;
using Spectre.Console.Rendering;

namespace MandoCode.Translators;

/// <summary>Builds widgets for MandoCode's custom elements with the node identity that
/// RazorConsole's layout introspection, focus and mouse hit-testing look widgets up by.</summary>
internal static class TranslatorWidgets
{
    public static string? Attribute(VNode node, string name)
        => node.Attributes.TryGetValue(name, out var value) ? value : null;

    public static bool HasClass(VNode node, string name)
        => Attribute(node, "class")?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.Ordinal) == true;

    /// <summary>Wraps Spectre content as a leaf. Animated content is tracked so the live display keeps
    /// refreshing it; static content is rendered once per size.</summary>
    public static Widget Spectre(WidgetTranslationContext context, VNode node, IRenderable renderable)
    {
        if (renderable is IAnimatedConsoleRenderable animated) context.TrackAnimation(animated);
        return new SpectreWidget(node.ID, renderable, node.Key, node.Attributes,
            renderOnce: renderable is not IAnimatedConsoleRenderable);
    }

    public static Widget Empty(VNode node) => new StackWidget(node.ID, [], key: node.Key, attributes: node.Attributes);
}
