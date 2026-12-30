using RazorConsole.Core.Abstractions.Rendering;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;

namespace MandoCode.Translators;

/// <summary>
/// Translates &lt;div class="ansi-region" data-content="..."&gt; nodes into
/// AnsiPassthroughRenderable instances that replay captured ANSI output.
/// </summary>
public sealed class AnsiPassthroughTranslator : IWidgetTranslator
{
    public Widget Translate(WidgetTranslationContext context, WidgetTranslationDelegate next, VNode node)
    {
        if (node.Kind != VNodeKind.Element
            || !string.Equals(node.TagName, "div", StringComparison.OrdinalIgnoreCase)
            || !TranslatorWidgets.HasClass(node, "ansi-region"))
            return next(node);

        var content = TranslatorWidgets.Attribute(node, "data-content");
        return string.IsNullOrEmpty(content)
            ? next(node)
            : TranslatorWidgets.Spectre(context, node, new AnsiPassthroughRenderable(content));
    }
}
