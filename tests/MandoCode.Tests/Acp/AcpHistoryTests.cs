using MandoCode.Acp.Protocol;
using MandoCode.Services.Acp;
using Xunit;

namespace MandoCode.Tests.Acp;

public class AcpHistoryTests
{
    [Fact]
    public void ToolIdsReusedInDifferentTurnsKeepSeparateHistoryRows()
    {
        var history = new AcpHistoryCollector();
        for (var turn = 0; turn < 2; turn++)
        {
            history.Add(new UserMessageChunk { Content = new TextContent("Turn " + turn) });
            history.Add(new ToolCall { ToolCallId = "same", Title = "Tool " + turn, Status = ToolCallStatuses.Completed });
        }
        Assert.Equal(new[] { "Tool 0", "Tool 1" }, history.Items().Where(i => i.Tool is not null).Select(i => i.Tool!.Title));
    }

    [Fact]
    public void ReplayKeepsCompletedToolResultsAndPlansInOrderWithoutThoughtsOrPendingTools()
    {
        var history = new AcpHistoryCollector();
        history.Add(new UserMessageChunk { Content = new TextContent("Fix the test") });
        history.Add(new ToolCall { ToolCallId = "read", Title = "Read test", Kind = ToolKinds.Read });
        history.Add(new ToolCallUpdate { ToolCallId = "read", Status = ToolCallStatuses.Completed,
            Content = [new ContentToolCallContent { Content = new TextContent("test source") }] });
        history.Add(new AgentThoughtChunk { Content = new TextContent("private thought") });
        history.Add(new ToolCall { ToolCallId = "pending", Title = "Old pending tool" });
        history.Add(new Plan { Entries = [new PlanEntry { Content = "Fix assertion", Status = PlanEntryStatuses.Completed }] });
        history.Add(new AgentMessageChunk { Content = new TextContent("Done") });
        var items = history.Items();
        Assert.Collection(items,
            i => Assert.Equal("user", i.Role),
            i => { Assert.Equal("Read test", i.Tool!.Title); Assert.Equal(ToolCallStatuses.Completed, i.Tool.Status); Assert.Single(i.Tool.Content!); },
            i => Assert.Equal("Fix assertion", Assert.Single(i.Plan!.Entries).Content),
            i => Assert.Equal("Done", i.Text));
        Assert.Equal(2, history.Messages().Count);
    }

    [Fact]
    public void LongHistoryRetainsOnlyRecentTurnsAndBoundsIndividualText()
    {
        var history = new AcpHistoryCollector();
        for (var i = 0; i < 100; i++)
        {
            history.Add(new UserMessageChunk { Content = new TextContent("question " + i) });
            history.Add(new AgentMessageChunk { Content = new TextContent("answer " + i) });
        }
        var messages = history.Messages();
        Assert.True(history.Truncated);
        Assert.Equal(AcpHistoryCollector.TurnLimit, messages.Count(m => m.Role == "user"));
        Assert.Equal("answer 99", messages[^1].Text);
        history.Add(new UserMessageChunk { Content = new TextContent(new string('x', AcpHistoryCollector.TextLimit * 5)) });
        Assert.Equal(AcpHistoryCollector.TextLimit, history.Messages()[^1].Text.Length);
    }

    [Fact]
    public void ToolOnlyReplayIsBoundedAndUpdatesDoNotCreateDuplicateRows()
    {
        var history = new AcpHistoryCollector();
        for (var i = 0; i < 1000; i++)
        {
            history.Add(new ToolCall { ToolCallId = i.ToString(), Status = ToolCallStatuses.Completed, Title = "Tool" });
            history.Add(new ToolCallUpdate { ToolCallId = i.ToString(), Status = ToolCallStatuses.Completed });
        }
        Assert.True(history.Truncated);
        Assert.Equal(AcpHistoryCollector.ItemLimit, history.Items().Count);
    }
}
