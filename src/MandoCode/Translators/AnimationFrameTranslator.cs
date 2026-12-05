using MandoCode.Services;
using RazorConsole.Core.Abstractions.Rendering;
using RazorConsole.Core.Rendering.Translation.Contexts;
using RazorConsole.Core.Rendering.Vdom;
using RazorConsole.Core.Vdom;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace MandoCode.Translators;

public sealed class AnimationFrameTranslator(AnimationFrameStore frames) : ITranslationMiddleware
{
    public IRenderable Translate(TranslationContext context, TranslationDelegate next, VNode node)
    {
        var id = VdomSpectreTranslator.GetAttribute(node, "data-animation-frame");
        return node.Kind == VNodeKind.Element && id is not null
            ? frames.Find(id) ?? new Text("") : next(node);
    }
}
