using MandoCode.Acp.Protocol;
using Spectre.Console.Rendering;

namespace MandoCode.Services.Acp;

/// <summary>Internal context acknowledgments stay out of the transcript; errors and actual tool activity stay visible.</summary>
public sealed class AcpContextUpdateSink(IAcpTurnSink inner) : IAcpTurnSink
{
    public void Preview(string? tail) { if (tail is null) inner.Preview(null); }
    public void Reply(string markdown) { }
    public void Activity(string label) => inner.Activity(label);
    public void Block(IRenderable block) => inner.Block(block);
    public void Notice(string text) => inner.Notice(text);
    public void Error(string text) => inner.Error(text);
    public void BeginToolActivities() => inner.BeginToolActivities();
    public bool ToolCall(ToolCallBase call) => inner.ToolCall(call);
    public void ToolDetail(string id, IRenderable detail) => inner.ToolDetail(id, detail);
    public void EndToolActivities(string status) => inner.EndToolActivities(status);
}
