using MandoCode.Models;
using MandoCode.Services;
using Xunit;

namespace MandoCode.Tests;

public sealed class TerminalNotifierTests
{
    [Theory]
    [InlineData("TERM_PROGRAM", "WezTerm", true)]
    [InlineData("TERM_PROGRAM", "iTerm.app", true)]
    [InlineData("TERM_PROGRAM", "ghostty", true)]
    [InlineData("TERM", "xterm-kitty", true)]
    [InlineData("TERM", "xterm-256color", false)]
    [InlineData("WT_SESSION", "1", false)]
    public void UsesOsc9OnlyWhereItIsANotification(string name, string value, bool osc9) =>
        Assert.Equal(osc9, TerminalNotifier.SupportsOsc9(key => key == name ? value : null));

    [Fact]
    public void MessageCannotEndItsSequenceOrGrowUnbounded()
    {
        Assert.Equal("MandoCode: 4;1;50]0;x", TerminalNotifier.Sanitize("4;1;50\u0007\u001b]0;x\u009c\r\n"));

        var cut = TerminalNotifier.Sanitize(string.Concat(Enumerable.Repeat("🙂", 200)));
        Assert.True(cut.Length <= 120);
        Assert.EndsWith("🙂…", cut);
    }

    [Theory]
    [InlineData(true, true, "WezTerm", "\u001b]9;MandoCode: done\u0007")]
    [InlineData(true, true, "other", "\u0007")]
    [InlineData(false, true, "WezTerm", "")]
    [InlineData(true, false, "WezTerm", "")]
    public void WritesOneSequenceOnlyWhenEnabledOnATerminal(bool enabled, bool terminal, string program, string expected)
    {
        var output = new StringWriter();
        using var scope = TuiConsole.Enter(new TuiSession(), output);

        new TerminalNotifier(_ => program, () => terminal)
            .Notify(new MandoCodeConfig { EnableNotifications = enabled }, "done");

        Assert.Equal(expected, output.ToString());
    }

    [Fact]
    public void NotificationsCanBeTurnedOffWithConfigSet()
    {
        var config = new MandoCodeConfig();
        Assert.True(config.EnableNotifications);

        Assert.True(ConfigKeySetter.TrySet(config, "notifications", "false").Ok);

        Assert.False(config.EnableNotifications);
        Assert.False(ConfigKeySetter.TrySet(config, "notifications", "maybe").Ok);
    }

    [Fact]
    public async Task OnlyRequestsForAttentionCarryNotificationText()
    {
        var menu = new ApprovalSelectCoordinator();
        var seen = new List<string?>();
        menu.StateChanged += () => seen.Add(menu.Attention);

        var approval = menu.RequestAsync([new("Yes", Spectre.Console.Color.Green)], attention: "approval needed");
        menu.Submit("Yes");
        var picker = menu.RequestAsync([new("Mode", Spectre.Console.Color.Green)]);
        menu.Submit("Mode");
        await Task.WhenAll(approval, picker);

        Assert.Equal(new[] { "approval needed", null, null, null }, seen);
    }
}
