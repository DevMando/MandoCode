using MandoCode.Services;
using RazorConsole.Core.Abstractions.Rendering;
using RazorConsole.Core.Layout;
using RazorConsole.Core.Vdom;
using Spectre.Console;

namespace MandoCode.Translators;

public sealed class TranscriptEntryTranslator(TuiSession session, AgentWorkspace? workspace = null, WorkspaceRegistry? registry = null) : IWidgetTranslator
{
    public Widget Translate(WidgetTranslationContext context, WidgetTranslationDelegate next, VNode node)
    {
        var id = TranslatorWidgets.Attribute(node, "data-transcript-entry");
        if (node.Kind != VNodeKind.Element || !long.TryParse(id, out var entryId)) return next(node);
        var owner = (registry?.Workspaces.SelectMany(w => w.Panes) ?? workspace?.Panes ?? []).FirstOrDefault(p => p.Session.Find(entryId) is not null);
        var content = owner?.Session.Find(entryId) ?? session.Find(entryId) ?? new Text("");
        return TranslatorWidgets.Spectre(context, node, PaneColors.Render(content, owner));
    }
}
