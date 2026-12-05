using System.Reflection;
using MandoCode.Components;
using MandoCode.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MandoCode.Tests;

public sealed class StartupPresentationTests
{
    [Theory]
    [InlineData(false, false, "", "Connecting to Ollama")]
    [InlineData(true, false, "Checking model…", "Checking model")]
    [InlineData(true, false, "Starting integrations…", "Starting integrations")]
    [InlineData(true, false, "", "Preparing prompt")]
    [InlineData(true, true, "", "Ready")]
    public async Task ReadyRequiresInputAndCompletedStartupStages(bool connected, bool inputReady, string stage, string expected)
    {
        var html = await RenderHome(new()
        {
            [nameof(HomeView.ConnectionChecked)] = connected,
            [nameof(HomeView.IsConnected)] = connected,
            [nameof(HomeView.InputReady)] = inputReady,
            [nameof(HomeView.StartupStage)] = stage
        });
        Assert.Contains(expected, html);
        if (expected != "Ready") Assert.DoesNotContain("Ready", html);
        else
        {
            Assert.Contains("/help", html);
            Assert.Contains("/model", html);
            Assert.DoesNotContain("/context-snap-import", html);
            Assert.DoesNotContain("/ollama-pull", html);
        }
    }

    [Fact]
    public async Task ConnectionAndModelFailuresKeepRecoveryMessagesInsteadOfReady()
    {
        var disconnected = await RenderHome(new()
        {
            [nameof(HomeView.ConnectionChecked)] = true,
            [nameof(HomeView.InputReady)] = true,
            [nameof(HomeView.OllamaEndpoint)] = "http://localhost:11434"
        });
        Assert.Contains("/retry", disconnected);
        Assert.DoesNotContain("Ready", disconnected);
        var warning = await RenderHome(new()
        {
            [nameof(HomeView.ConnectionChecked)] = true,
            [nameof(HomeView.IsConnected)] = true,
            [nameof(HomeView.InputReady)] = true,
            [nameof(HomeView.ModelWarning)] = "Choose another model with /model."
        });
        Assert.Contains("Choose another model", warning);
        Assert.DoesNotContain("Ready", warning);
    }

    [Fact]
    public async Task MainWelcomeKeepsArtworkWhileSplitAndAdditionalPanesAreCompact()
    {
        await using var services = Acp.AcpTestHost.Services();
        var workspace = services.GetRequiredService<WorkspaceRegistry>().Active;
        var first = workspace.Add();
        first.Width = 120;
        first.Height = 30;
        var banner = new Banner();
        typeof(Banner).GetProperty(nameof(Banner.Pane))!.SetValue(banner, first);
        bool Compact() => (bool)typeof(Banner).GetProperty("Compact", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(banner)!;
        Assert.False(Compact());
        first.Width = 60;
        Assert.True(Compact());
        first.Width = 120;
        var second = workspace.Add();
        Assert.True(Compact());
        typeof(Banner).GetProperty(nameof(Banner.Pane))!.SetValue(banner, second);
        second.Width = 120;
        second.Height = 30;
        Assert.True(Compact());
        workspace.Close(first);
        Assert.True(Compact()); // Additional agent stays compact even alone.
    }

    private static async Task<string> RenderHome(Dictionary<string, object?> parameters)
    {
        await using var services = Acp.AcpTestHost.Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<HomeView>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }
}
