using MandoCode.Services;
using RazorConsole.Core.Abstractions.Rendering;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;
using Spectre.Console;

namespace MandoCode.Translators;

public sealed class AnimationFrameTranslator(AnimationFrameStore frames) : IWidgetTranslator
{
    public Widget Translate(WidgetTranslationContext context, WidgetTranslationDelegate next, VNode node)
    {
        var id = TranslatorWidgets.Attribute(node, "data-animation-frame");
        return node.Kind == VNodeKind.Element && id is not null
            ? TranslatorWidgets.Spectre(context, node, frames.Find(id) ?? new Text(""))
            : next(node);
    }
}
