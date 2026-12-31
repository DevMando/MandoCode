using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using MandoCode.Components;
using MandoCode.Models;
using MandoCode.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RazorConsole.Core;
using RazorConsole.Core.Rendering;
using Xunit;

namespace MandoCode.Tests;

[Trait("Category", "Unit")]
public class OllamaStartupTests
{
    [Theory]
    [InlineData(MandoCodeConfig.OllamaStartupAlways, true)]
    [InlineData(MandoCodeConfig.OllamaStartupWhenNeeded, false)]
    public async Task SavedChoiceIsUsedWithoutAsking(string mode, bool expected)
    {
        var asked = 0;
        var connect = await new OllamaStartupGate().ResolveAsync(mode, hasAcpAgents: true, () => { asked++; return Task.FromResult<bool?>(true); });
        Assert.Equal(expected, connect);
        Assert.Equal(0, asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(MandoCodeConfig.OllamaStartupAsk)]
    public async Task PanesStartingTogetherShareOneQuestion(string? mode)
    {
        var gate = new OllamaStartupGate();
        var answer = new TaskCompletionSource<bool?>();
        var asked = 0;
        Task<bool?> Ask() { asked++; return answer.Task; }
        var first = gate.ResolveAsync(mode, hasAcpAgents: true, Ask);
        var second = gate.ResolveAsync(mode, hasAcpAgents: true, Ask);
        answer.SetResult(false);
        Assert.False(await first);
        Assert.False(await second);
        Assert.False(await gate.ResolveAsync(mode, hasAcpAgents: true, Ask));
        Assert.Equal(1, asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(MandoCodeConfig.OllamaStartupAsk)]
    [InlineData(MandoCodeConfig.OllamaStartupAlways)]
    public async Task WithoutAcpAgentsStartupConnectsWithoutAsking(string? mode)
    {
        var asked = 0;
        var connect = await new OllamaStartupGate().ResolveAsync(mode, hasAcpAgents: false, () => { asked++; return Task.FromResult<bool?>(false); });
        Assert.True(connect);
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task AnExplicitWhenNeededSettingIsKeptWithoutAcpAgents()
    {
        var connect = await new OllamaStartupGate().ResolveAsync(MandoCodeConfig.OllamaStartupWhenNeeded, hasAcpAgents: false, () => Task.FromResult<bool?>(true));
        Assert.False(connect);
    }

    [Fact]
    public async Task ClosingTheAskingPaneLetsAWaitingPaneAsk()
    {
        var gate = new OllamaStartupGate();
        var closed = new TaskCompletionSource<bool?>();
        var first = gate.ResolveAsync(null, hasAcpAgents: true, () => closed.Task);
        var second = gate.ResolveAsync(null, hasAcpAgents: true, () => Task.FromResult<bool?>(true));
        closed.SetResult(null);
        Assert.Null(await first);
        Assert.True(await second);
    }

    [Theory]
    [InlineData("always")]
    [InlineData("when-needed")]
    [InlineData("ask")]
    public void SettingReachesTheDefaultsAndEveryOpenAgent(string value)
    {
        var saved = new MandoCodeConfig { AllowPersistence = false };
        var defaults = new AgentModelDefaults(saved);
        var agent = new MandoCodeConfig();
        defaults.UpdateSetting("ollamaStartup", value, new[] { agent });
        Assert.Equal(value, saved.OllamaStartup);
        Assert.Equal(value, agent.OllamaStartup);
    }

    [Fact]
    public void UnknownValueIsRejected()
    {
        var config = new MandoCodeConfig();
        Assert.False(ConfigKeySetter.TrySet(config, "ollamaStartup", "sometimes").Ok);
        Assert.Null(config.OllamaStartup);
    }
}

[Collection("TUI console routing")]
[Trait("Category", "Component")]
public sealed class DeferredOllamaConnectionTests
{
    [Fact]
    public async Task WhenNeededStartupSendsNothingUntilTheConnectionIsNeeded()
    {
        using var ollama = new FakeOllama();
        var registrations = new ServiceCollection().AddLogging();
        registrations.AddRazorConsoleServices();
        registrations.AddSingleton<ITerminalViewport>(new Viewport());
        registrations.AddSingleton<IHostApplicationLifetime, Lifetime>();
        Program.RegisterAgentServices(registrations, new MandoCodeConfig
        {
            EnableThemeCustomization = false, AllowPersistence = false, UseAgentNames = false,
            OllamaEndpoint = ollama.Url, ModelName = "test:cloud",
            OllamaStartup = MandoCodeConfig.OllamaStartupWhenNeeded
        }, Path.GetTempPath());
        await using var services = registrations.BuildServiceProvider();
        services.GetRequiredService<AgentWorkspace>().Add();
        ProbeApp app = null!;
        RenderFragment<AgentPane> body = _ => builder =>
        {
            builder.OpenComponent<ProbeApp>(0);
            builder.AddAttribute(1, nameof(ProbeApp.Ready), (Action<ProbeApp>)(value => app = value));
            builder.CloseComponent();
        };
        await using var renderer = await WidgetRendererHarness.MountAsync<AgentWorkspaceView>(services, new() { ["AgentBody"] = body });

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await app.Call("InitializeConnectionAsync");
            await app.Ai.RefreshSettingsAsync(app.Settings);
        });
        Assert.Equal(0, ollama.Requests);
        Assert.True(app.Field<bool>("_connectionDeferred"));
        Assert.False(app.Connected);

        await renderer.Dispatcher.InvokeAsync(() => app.Call("ConnectIfDeferredAsync"));
        Assert.True(ollama.Requests > 0);
        Assert.True(app.Connected);
        Assert.False(app.Field<bool>("_connectionDeferred"));
    }

    public sealed class ProbeApp : App
    {
        [Parameter] public Action<ProbeApp> Ready { get; set; } = default!;
        public AIService Ai => (AIService)Property("AI");
        public MandoCodeConfig Settings => (MandoCodeConfig)Property("Config");
        public bool Connected => _isConnected;
        protected override void OnInitialized() { base.OnInitialized(); Ready(this); }
        protected override Task OnAfterRenderAsync(bool firstRender) => Task.CompletedTask;
        public Task Call(string name) => (Task)typeof(App).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(this, null)!;
        public T Field<T>(string name) => (T)typeof(App).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(this)!;
        private object Property(string name) => typeof(App).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(this)!;
    }

    private sealed class FakeOllama : IDisposable
    {
        private readonly HttpListener _listener = new();
        private int _requests;
        public string Url { get; }
        public int Requests => Volatile.Read(ref _requests);

        public FakeOllama()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            Url = $"http://localhost:{((IPEndPoint)free.LocalEndpoint).Port}";
            free.Stop();
            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            _ = Serve();
        }

        private async Task Serve()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { return; }
                Interlocked.Increment(ref _requests);
                var body = Encoding.UTF8.GetBytes("""{"models":[],"capabilities":["completion","tools"]}""");
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            }
        }

        public void Dispose() => _listener.Close();
    }

    private sealed class Viewport : ITerminalViewport
    {
        public int Width => 120;
        public int Height => 40;
        public event Action? OnResized { add { } remove { } }
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }
}
