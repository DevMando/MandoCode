using MandoCode.Acp.Protocol;
using MandoCode.Services.Acp;
using Spectre.Console;
using Xunit;
namespace MandoCode.Tests.Acp;
public class AcpContextUpdateSinkTests
{
    [Fact]
    public async Task InternalAcknowledgmentStaysQuietButFailuresAndToolsRemainVisible()
    {
        var inner = new RecordingSink();
        var sink = new AcpContextUpdateSink(inner);
        var runtime = new FakeRuntime();
        runtime.Send(FakeRuntime.Text("Noted: new folder"));
        runtime.Succeed(StopReasons.EndTurn);
        var result = await new AcpTurnDriver(sink).RunAsync(runtime, [new TextContent("update")], CancellationToken.None);
        Assert.Null(result.Error);
        Assert.Empty(inner.Replies);
        Assert.DoesNotContain(inner.Of("preview"), preview => preview.Contains("Noted"));
        sink.Error("Usage limit");
        sink.Notice("Cancelled");
        var output = new Text("Actual tool output");
        sink.Block(output);
        Assert.Contains("Usage limit", inner.Of("error"));
        Assert.Contains("Cancelled", inner.Of("notice"));
        Assert.Same(output, Assert.Single(inner.Blocks));
    }
}
