using Spectre.Console;
using Spectre.Console.Rendering;

namespace MandoCode.Services;

public static class CliAgentExchangeRenderer
{
    public static string Title(string from, string to, string kind = "question") =>
        $"{CliAgentPresentation.PlainName(from)} → {CliAgentPresentation.PlainName(to)} · " + (kind switch
        {
            "question" => "Question", "task" => "Task", "review" => "Review", "handoff" => "Handoff", "message" => "Message", _ => kind
        });

    /// <summary>The parent exchange already identifies the participants and status.</summary>
    public static IRenderable Section(string label, string text, string? projectRoot = null, IEnumerable<string>? agentNames = null)
    {
        IRenderable body;
        try { body = MarkdownHtmlRenderer.BuildRenderable(text, projectRoot, agentNames); }
        catch { body = new Text(text); }
        return new Rows(new Text(label, new Style(Color.Grey)), body);
    }

    public static IRenderable Result(string heading, string answer, bool success, string? projectRoot = null, bool headingIsMarkup = false, IEnumerable<string>? agentNames = null)
    {
        IRenderable body;
        try { body = MarkdownHtmlRenderer.BuildRenderable(answer, projectRoot, agentNames); }
        catch { body = new Text(answer); }
        return new Panel(body)
        {
            Header = new PanelHeader(headingIsMarkup ? heading : Markup.Escape(heading)),
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(success ? Color.Green : Color.Yellow),
            Padding = new Padding(1, 1, 1, 1),
            Expand = true
        };
    }
}
