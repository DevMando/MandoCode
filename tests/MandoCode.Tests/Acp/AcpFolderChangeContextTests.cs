using MandoCode.Models;
using MandoCode.Services.Acp;
using Xunit;

namespace MandoCode.Tests.Acp;

public class AcpFolderChangeContextTests
{
    [Fact]
    public void NoticeNamesBothFoldersAndDoesNotCarryHistoryWithoutConsent()
    {
        var context = new AcpFolderChangeContext("old-project", "new-project", "opaque session", [new ChatMsg { Role = "user", Text = "private topic" }]);
        var note = context.BuildNotice(false, false);
        Assert.Equal("opaque session", context.Resume!.SessionId);
        Assert.Contains("old-project", note);
        Assert.Contains("Use new-project", note);
        Assert.Contains("Re-read files", note);
        Assert.Contains("without using tools", note);
        Assert.DoesNotContain("private topic", note);
        Assert.Contains("private topic", context.BuildNotice(false, true));
    }

    [Fact]
    public void HandoffIsBoundedRecentTextAndSnapshotsTheMessages()
    {
        var messages = Enumerable.Range(0, 10).Select(i => new ChatMsg { Role = "user", Text = "turn " + i }).ToList();
        var context = new AcpFolderChangeContext("old", "new", null, messages);
        messages[^1].Text = "changed";
        Assert.DoesNotContain("turn 0", context.RecentContext);
        Assert.Contains("turn 9", context.RecentContext);
        Assert.DoesNotContain("changed", context.RecentContext);
        var large = new AcpFolderChangeContext("old", "new", null,
            [new ChatMsg { Role = "assistant", Text = new string('x', 100000) + "latest end" }]);
        Assert.True(large.RecentContext.Length <= AcpFolderChangeContext.MaxHandoffChars);
        Assert.EndsWith("latest end", large.RecentContext);
    }

    [Fact]
    public void ContinuingAcrossSeveralFoldersRetainsUnsentContextWithinABound()
    {
        var context = new AcpFolderChangeContext("B", "C", "id", [], "unsent earlier handoff");
        Assert.Contains("unsent earlier handoff", context.BuildNotice(true, false));
        Assert.DoesNotContain("unsent earlier handoff", context.BuildNotice(false, false));
    }
}
