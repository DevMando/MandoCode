using MandoCode.Services;
using MandoCode.Services.Acp;
using RazorConsole.Core.Abstractions.Rendering;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Rendering.ComponentMarkup;
using RazorConsole.Core.Vdom;
using Spectre.Console;

namespace MandoCode.Translators;

public sealed class TranscriptEntryTranslator(TuiSession session, AgentWorkspace? workspace = null, WorkspaceRegistry? registry = null, TranscriptMeasureCache? measurements = null) : IWidgetTranslator
{
    public Widget Translate(WidgetTranslationContext context, WidgetTranslationDelegate next, VNode node)
    {
        var id = TranslatorWidgets.Attribute(node, "data-transcript-entry");
        if (node.Kind != VNodeKind.Element || !long.TryParse(id, out var entryId)) return next(node);
        var owner = (registry?.Workspaces.SelectMany(w => w.Panes) ?? workspace?.Panes ?? []).FirstOrDefault(p => p.Session.Find(entryId) is not null);
        var content = owner?.Session.Find(entryId) ?? session.Find(entryId) ?? new Text("");
        // A finished transcript block reuses its wrapped lines. ACP tool activity updates itself in place and
        // animations change every frame, so they, and content that is not a transcript block (autocomplete,
        // settings and other registered renderables), are measured each time as before.
        if (measurements is not null && owner is not null && content is not AcpToolActivity and not IAnimatedConsoleRenderable
            && measurements.Position(owner.Session, entryId) is var (index, count))
            return new CachedTranscriptWidget(node, measurements.Track(owner.Session, index, count, node.ID, content), owner);
        return TranslatorWidgets.Spectre(context, node, PaneColors.Render(content, owner));
    }
}
