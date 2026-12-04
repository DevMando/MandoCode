using MandoCode.Acp.Protocol;
using MandoCode.Services.Acp;
using Xunit;

namespace MandoCode.Tests.Acp;

public class AcpSessionPickerTests
{
    private readonly string _folder = Path.GetTempPath();
    private sealed class Choice(int? pick) : IAcpChoicePrompt
    {
        public IReadOnlyList<AcpChoice> Entries = [];
        public int Initial;
        public Task<string?> ChooseAsync(string heading, IReadOnlyList<AcpChoice> choices, int initialIndex = 0)
        {
            Entries = choices; Initial = initialIndex;
            return Task.FromResult(pick is { } i ? choices[i].Label : null);
        }
    }
    private SessionInfo Session(string id, string? cwd = null, string title = "Same title", string updated = "2026-12-03T00:00:00Z") =>
        new() { SessionId = id, Cwd = cwd ?? _folder, Title = title, UpdatedAt = updated };

    [Fact]
    public async Task PickerSortsFiltersDeduplicatesAndReturnsOriginalOpaqueId()
    {
        var prompt = new Choice(1);
        var opaque = "session with spaces $(literal)";
        var result = await AcpSessionPicker.ChooseAsync([
            Session(opaque, updated: "2026-12-01T00:00:00Z"), Session("new"), Session("new"),
            Session("outside", Path.Combine(_folder, "other-project")), Session("bad\n")], _folder, opaque, prompt, _ => { });
        Assert.True(result.Proceed); Assert.Equal(opaque, result.SessionId);
        Assert.Equal(2, prompt.Entries.Count); Assert.Equal(1, prompt.Initial);
        Assert.Contains("new", prompt.Entries[0].Label);
    }

    [Fact]
    public async Task EscapeCancelsWithoutASelection()
    {
        var result = await AcpSessionPicker.ChooseAsync([Session("a"), Session("b")], _folder, "a", new Choice(null), _ => { });
        Assert.False(result.Proceed); Assert.Null(result.SessionId);
    }

    [Fact]
    public async Task SingleSessionIsSelectedWithoutPromptAndEmptyListStartsNew()
    {
        var prompt = new Choice(null);
        var single = await AcpSessionPicker.ChooseAsync([Session("only")], _folder, null, prompt, _ => { });
        Assert.Equal("only", single.SessionId); Assert.Empty(prompt.Entries);
        var none = await AcpSessionPicker.ChooseAsync([], _folder, "stale", prompt, _ => { });
        Assert.True(none.Proceed); Assert.Null(none.SessionId); Assert.Empty(prompt.Entries);
    }

    [Fact]
    public async Task NoListSupportUsesRememberedSessionAndExplainsFallback()
    {
        var notices = new List<string>();
        var result = await AcpSessionPicker.ChooseAsync(null, _folder, "remembered", new Choice(null), notices.Add);
        Assert.Equal("remembered", result.SessionId);
        Assert.Contains("does not support choosing", Assert.Single(notices));
    }

    [Fact]
    public async Task PickerCapsChoicesAndSanitizesDisplayWithoutChangingIds()
    {
        var prompt = new Choice(0);
        var sessions = Enumerable.Range(0, 200).Select(i => Session("id-" + i, title: "title\n\u001b[31m" + new string('a', 100))).ToArray();
        var result = await AcpSessionPicker.ChooseAsync(sessions, _folder, null, prompt, _ => { });
        Assert.Equal(AcpSessionPicker.Limit, prompt.Entries.Count);
        Assert.Equal("id-0", result.SessionId);
        Assert.All(prompt.Entries, c => Assert.DoesNotContain(c.Caption!, char.IsControl));
        Assert.All(prompt.Entries, c => Assert.StartsWith("title", c.Caption));
    }

    [Fact]
    public void DatesUseLocalTimeAndDoNotExposeRawIsoOrInvalidMetadata()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test Pacific", TimeSpan.FromHours(-8), "Test Pacific", "Test Pacific");
        Assert.Equal("Dec 1 · 9:57 PM", AcpSessionPicker.FormatDate("2026-12-02T05:57:36.140Z", zone));
        Assert.Equal("Date unavailable", AcpSessionPicker.FormatDate("not a timestamp", zone));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bad\n")]
    public void InvalidIdsAreRejected(string id) => Assert.False(AcpSessionPicker.ValidId(id));

    [Fact]
    public void LongIdsAreRejectedButShellCharactersAreOpaque()
    {
        Assert.False(AcpSessionPicker.ValidId(new string('x', 1025)));
        Assert.True(AcpSessionPicker.ValidId("opaque $(literal); id"));
    }
}
