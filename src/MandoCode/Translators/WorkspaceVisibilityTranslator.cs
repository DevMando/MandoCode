using RazorConsole.Core.Abstractions.Rendering;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;

namespace MandoCode.Translators;

/// <summary>Hide presentation without removing the mounted agent component tree.</summary>
public sealed class WorkspaceVisibilityTranslator : IWidgetTranslator
{
    public Widget Translate(WidgetTranslationContext context, WidgetTranslationDelegate next, VNode node)
        => TranslatorWidgets.Attribute(node, "data-workspace-hidden") == "true"
            ? TranslatorWidgets.Empty(node) : next(node);
}
