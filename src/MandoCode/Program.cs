using MandoCode.Components;
using MandoCode.Models;
using MandoCode.Services;
using MandoCode.Plugins;
using MandoCode.Translators;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RazorConsole.Core;
using RazorConsole.Core.Abstractions.Rendering;
using System.Runtime.InteropServices;
using System.Text;

namespace MandoCode;

class Program
{
    static async Task Main(string[] args)
    {
        // Process-wide backstop against runaway regex backtracking. Any regex — ours or a
        // library's — that doesn't set its own match timeout will throw after this budget
        // instead of pinning a CPU core forever (the failure mode behind several freezes:
        // catastrophic backtracking in syntax highlighting and response parsing). 10s is
        // generous on purpose: it's a last resort, not the primary guard (the highlighter
        // sets its own 1s, the markdown renderer its own cap), so it must never trip on
        // legitimately large rendering. Sites that catch RegexMatchTimeoutException degrade
        // to plain/raw output and keep going. MUST be set before any Regex is constructed,
        // so it's the first line of Main. (Does not affect the non-regex tokenizer loop —
        // that's guarded structurally by forward progress, not a timeout.)
        AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(10));

        // Set console encoding to UTF-8 for Unicode characters (spinners, emojis, etc.)
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        // Internal stdio endpoint: never start the TUI or write status text to stdout.
        if (args is ["--acp-mcp-bridge"])
        {
            Environment.ExitCode = await Services.Acp.AcpMcpProxy.RunAsync();
            return;
        }

        // Handle config commands first
        if (args.Length > 0 && args[0].ToLower() == "--config")
        {
            await HandleConfigCommandAsync(args.Skip(1).ToArray());
            return;
        }

        // Preflight diagnostic — fast, non-interactive. Useful when troubleshooting why
        // mandocode won't connect; readme points users at it.
        if (args.Length > 0 && args[0].ToLower() == "--doctor")
        {
            Environment.ExitCode = await RunDoctorAsync();
            return;
        }

        // ACP agent probe — launches a configured agent (after the same trust question as /agent-acp),
        // runs initialize + session/new and prints the result.
        if (args.Length > 0 && args[0].ToLower() == "--acp-probe")
        {
            Environment.ExitCode = await RunAcpProbeAsync(args.Skip(1).ToArray());
            return;
        }

        // Get project root from the first POSITIONAL arg (flags like --continue/-c are not
        // folder names) or use the current directory. App.razor applies the same filtering
        // when it re-reads the raw command line.
        var positional = args.Where(a => !a.StartsWith('-')).ToArray();
        var projectRoot = positional.Length > 0 ? positional[0] : Environment.CurrentDirectory;

        var toolUpdate = new ToolUpdateService();
        var hostBuilder = Host.CreateDefaultBuilder(args)
            .UseRazorConsole<MandoCodeRoot>();

        hostBuilder.ConfigureServices(services =>
        {
            services.AddSingleton(toolUpdate);
            services.AddSingleton(new StartupIntroState(!Console.IsInputRedirected && !Console.IsOutputRedirected
                && !string.Equals(Environment.GetEnvironmentVariable("TERM"), "dumb", StringComparison.OrdinalIgnoreCase)));
            // The widget canvas owns visible output; legacy output joins the transcript.
            services.Configure<ConsoleAppOptions>(options =>
            {
                options.RenderingPipeline = RazorConsoleRenderingPipeline.WidgetLayout;
                options.ConsoleLiveDisplayOptions.UseAlternateScreenBuffer = true;
                options.ConsoleLiveDisplayOptions.EnableMouseEvents = true;
                // Present a complete frame together on terminals supporting mode 2026.
                options.ConsoleLiveDisplayOptions.EnableSynchronizedUpdates = true;
                options.EnableTerminalResizing = true;
            });

            // Load configuration
            var config = MandoCodeConfig.Load();

            // Override with environment variables if set
            var envEndpoint = Environment.GetEnvironmentVariable("OLLAMA_ENDPOINT");
            if (!string.IsNullOrEmpty(envEndpoint))
            {
                config.OllamaEndpoint = envEndpoint;
            }

            var envModel = Environment.GetEnvironmentVariable("OLLAMA_MODEL");
            if (!string.IsNullOrEmpty(envModel))
            {
                config.ModelName = envModel;
            }

            RegisterAgentServices(services, config, projectRoot);

            // Configure console options
            services.Configure<ConsoleAppOptions>(options =>
            {
                options.AutoClearConsole = false;
            });
        });

        using (var host = hostBuilder.Build())
        using (var outputScope = host.Services.CreateScope())
        using (var frames = FrameBufferedOutput.Attach(Spectre.Console.AnsiConsole.Console))
        using (var tuiOutput = TuiConsole.Begin(outputScope.ServiceProvider.GetRequiredService<TuiSession>()))
            await host.RunAsync();
        try { toolUpdate.Launch(); }
        catch (Exception ex)
        {
            Console.WriteLine("Could not start the update: " + ex.Message);
            Console.WriteLine("Run manually: dotnet tool update -g MandoCode");
            Environment.ExitCode = 1;
        }
    }

    internal static void RegisterAgentServices(IServiceCollection services, MandoCodeConfig config, string projectRoot)
    {
        config.DefaultAgentModel ??= config.GetEffectiveModelName();
        config.DefaultAgentOptions ??= AgentSettingsDraft.Capture(config);
        services.AddSingleton(new SnapshotStore(config.AllowPersistence ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mandocode", "snapshots.json") : null));
        services.AddScoped<SnapshotContext>();
        services.AddScoped<ClipboardImageStore>();
        services.AddSingleton<WindowsClipboardImageReader>();
        services.AddSingleton<IClipboardImageReader>(sp => sp.GetRequiredService<WindowsClipboardImageReader>());
        services.AddSingleton<IClipboardTextReader>(sp => sp.GetRequiredService<WindowsClipboardImageReader>());
        services.AddSingleton<CliDelegations>();
        services.AddSingleton(new Services.TerminalNotifier());
        services.AddSingleton(new AgentModelDefaults(config));
        services.AddSingleton(new CliIntegrationCoordinator(config));
        // Register configuration per agent
        services.AddScoped(_ =>
        {
            var copy = System.Text.Json.JsonSerializer.Deserialize<MandoCodeConfig>(System.Text.Json.JsonSerializer.Serialize(config))!;
            copy.AllowPersistence = config.AllowPersistence;
            copy.ModelName = config.DefaultAgentModel;
            copy.ModelPath = null;
            return copy;
        });

        // Register ProjectRootAccessor per agent
        services.AddScoped(_ => new ProjectRootAccessor(projectRoot));

        // Register SpinnerService per agent
        services.AddScoped<SpinnerService>();

        // An ACP pane's external agent lives in the pane's scope, so closing the pane ends its process tree
        services.AddScoped<Services.Acp.AcpRuntimeHolder>();

        // Register UpdateCheckService — background NuGet "newer version available" nag
        services.AddScoped<UpdateCheckService>();

        // Register OperationDisplayRenderer per agent
        services.AddScoped<OperationDisplayRenderer>();

        // Register CancelKeyCoordinator — pauses App's background Escape listener
        // while a Spectre prompt is active so arrow keys aren't silently eaten.
        services.AddScoped<CancelKeyCoordinator>();

        // Register InstructionPromptCoordinator — bridges DiffApprovalHandler's
        // "Provide new instructions" path to a VDOM TextInput in App.razor.
        services.AddScoped<InstructionPromptCoordinator>();

        // Register ApprovalSelectCoordinator — bridges DiffApprovalHandler's approval
        // menus to a VDOM ApprovalSelect in App.razor, so they no longer run through
        // Spectre's blocking SelectionPrompt (whose ReadKey races the keyboard pump and
        // could hang a plan step with the spinner already stopped).
        services.AddScoped<ApprovalSelectCoordinator>();

        // Register ApprovalPromptGate — serializes all approval prompts so concurrent
        // tool invocations can't open two blocking Spectre prompts at once.
        services.AddScoped<ApprovalPromptGate>();

        // Register DiffApprovalHandler per agent
        services.AddScoped<DiffApprovalHandler>();

        // Register ShellCommandHandler per agent
        services.AddScoped<ShellCommandHandler>();

        // Register TokenTrackingService per agent
        services.AddScoped<TokenTrackingService>();

        // Register PlanHandoff per agent — bridges propose_plan tool calls to the UI
        services.AddScoped<PlanHandoff>();

        // Register SkillLoader per agent — scans user + project skill dirs at startup
        services.AddScoped(provider =>
        {
            var cfg = provider.GetRequiredService<MandoCodeConfig>();
            var projectRootAccessor = provider.GetRequiredService<ProjectRootAccessor>();
            return new SkillLoader(cfg, projectRootAccessor);
        });

        // MCP lifecycle — manager owns client connections, gate guards first-use approvals.
        // Manager.StartAllAsync() is invoked from App.razor's initial render so the UI is
        // ready to surface connection failures inline.
        services.AddScoped(provider => new McpClientManager(provider.GetRequiredService<MandoCodeConfig>()));
        services.AddScoped(provider => new McpApprovalGate(provider.GetRequiredService<MandoCodeConfig>()));

        // Keep the terminal palette alive when an individual agent closes.
        services.AddSingleton<TerminalPaletteService>();
        services.AddScoped(provider =>
        {
            var cfg = provider.GetRequiredService<MandoCodeConfig>();
            var tokenTracker = provider.GetRequiredService<TokenTrackingService>();
            var projectRootAccessor = provider.GetRequiredService<ProjectRootAccessor>();
            return new TerminalThemeService(cfg, tokenTracker, projectRootAccessor, provider.GetRequiredService<TerminalPaletteService>());
        });

        // Register AIService per agent
        services.AddScoped(provider =>
        {
            var cfg = provider.GetRequiredService<MandoCodeConfig>();
            var tokenTracker = provider.GetRequiredService<TokenTrackingService>();
            var projectRootAccessor = provider.GetRequiredService<ProjectRootAccessor>();
            var planHandoff = provider.GetRequiredService<PlanHandoff>();
            var skillLoader = provider.GetRequiredService<SkillLoader>();
            var mcpManager = provider.GetRequiredService<McpClientManager>();
            var mcpGate = provider.GetRequiredService<McpApprovalGate>();
            var spinner = provider.GetRequiredService<SpinnerService>();
            return new AIService(projectRootAccessor, cfg, tokenTracker, planHandoff, skillLoader, mcpManager, mcpGate, spinner);
        });

        // Register TaskPlannerService per agent
        services.AddScoped(provider =>
        {
            var aiService = provider.GetRequiredService<AIService>();
            var cfg = provider.GetRequiredService<MandoCodeConfig>();
            return new TaskPlannerService(aiService, cfg);
        });

        // Plans always run through the workflow runner; TaskPlannerService above remains the
        // decision heuristic and proposal mapper.
        services.AddScoped<IPlanStepExecutor>(provider =>
            new AiServicePlanStepExecutor(provider.GetRequiredService<AIService>()));

        services.AddScoped(provider => new PlanRunnerSelector(
            provider.GetRequiredService<MandoCodeConfig>(),
            provider.GetRequiredService<IPlanStepExecutor>(),
            provider.GetRequiredService<PlanHandoff>(),
            provider.GetRequiredService<ProjectRootAccessor>(),
            provider.GetRequiredService<AgentIdentity>().CheckpointId));

        // Register MusicPlayerService per agent
        services.AddScoped(provider =>
        {
            var cfg = provider.GetRequiredService<MandoCodeConfig>();
            return new MusicPlayerService(cfg);
        });

        // Register FileAutocompleteProvider per agent
        services.AddScoped(provider =>
        {
            var cfg = provider.GetRequiredService<MandoCodeConfig>();
            var ignoreDirs = new HashSet<string>(MandoCodeConfig.DefaultIgnoreDirectories);
            foreach (var dir in cfg.IgnoreDirectories) ignoreDirs.Add(dir);
            var projectRootAccessor = provider.GetRequiredService<ProjectRootAccessor>();
            return new FileAutocompleteProvider(projectRootAccessor, ignoreDirs);
        });

        // Register InputStateMachine per agent (shared between imperative + VDOM input).
        // Commands are sourced from MandoCode.Models.SlashCommands so that the
        // state machine and CommandAutocomplete can't drift apart.
        services.AddScoped(provider =>
        {
            var fileProvider = provider.GetRequiredService<FileAutocompleteProvider>();
            var commands = SlashCommands.All.ToDictionary(kv => kv.Key, kv => kv.Value);
            var config = provider.GetRequiredService<MandoCodeConfig>();
            var acp = provider.GetRequiredService<Services.Acp.AcpRuntimeHolder>();
            return new InputStateMachine(commands, fileProvider,
                command => SlashCommands.IsAvailable(command, config)
                           && !(acp.IsAcpPane && (MandoCode.Services.Acp.AcpPaneRestrictions.IsCommandBlocked(command)
                                                  || !MandoCode.Services.Acp.AcpPaneRestrictions.IsListed(command, acp.Runtime))),
                commandSource: () => acp.IsAcpPane
                    ? Services.Acp.AcpAgentCommandCatalog.Describe(acp.Runtime)
                    : SlashCommands.All);
        });

        // Retain rich markdown/tool renderables inside the widget conversation.
        services.AddSingleton<AnimationFrameStore>();
        services.AddScoped<TuiSession>();
        services.AddScoped<AgentIdentity>();
        services.AddSingleton<AgentWorkspace>();
        services.AddSingleton<WorkspaceRegistry>();
        services.AddSingleton<AgentArchiveStore>();
        services.AddSingleton<OllamaConnectionRecovery>();
        services.AddSingleton<OllamaStartupGate>();
        services.Insert(0, ServiceDescriptor.Singleton<ITranslationMiddleware, WorkspaceVisibilityTranslator>());
        services.Insert(1, ServiceDescriptor.Singleton<ITranslationMiddleware>(provider => new TranscriptEntryTranslator(new TuiSession(), provider.GetRequiredService<AgentWorkspace>(), provider.GetRequiredService<WorkspaceRegistry>())));
        services.Insert(2, ServiceDescriptor.Singleton<ITranslationMiddleware, AnimationFrameTranslator>());

        // Register AnsiPassthrough translator for VDOM integration
        services.AddSingleton<ITranslationMiddleware, AnsiPassthroughTranslator>();

    }

    /// <summary>
    /// Preflight check printed in plain text so it works in any terminal. Returns the
    /// suggested process exit code (0 = all good, 1 = at least one problem).
    /// </summary>
    static async Task<int> RunAcpProbeAsync(string[] probeArgs)
    {
        var parsed = Services.Acp.AcpConnectionProbe.Parse(probeArgs, Environment.CurrentDirectory, Console.Error);
        if (parsed is not { } request)
            return Services.Acp.AcpConnectionProbe.ExitUsage;

        // acpAgents come from the user's own config only.
        var config = MandoCodeConfig.Load();
        return await Services.Acp.AcpConnectionProbe.RunAsync(
            request.Name, config.AcpAgents, request.WorkingDirectory,
            new Services.Acp.AcpAgentLauncher(new Services.Acp.FileTrustStore()),
            Services.Acp.AcpConnectionProbe.ConsoleConfirm(Console.Out, Console.ReadLine),
            Console.Out, Console.Error);
    }

    static async Task<int> RunDoctorAsync()
    {
        var problems = 0;
        Console.WriteLine("MandoCode Doctor");
        Console.WriteLine("================");

        Console.WriteLine($".NET runtime    : {Environment.Version}");
        Console.WriteLine($"OS              : {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        Console.WriteLine($"Config file     : {MandoCodeConfig.GetDefaultConfigPath()}");

        var config = MandoCodeConfig.Load();
        Console.WriteLine($"Ollama endpoint : {config.OllamaEndpoint}");
        Console.WriteLine($"Configured model: {config.GetEffectiveModelName()}");

        var cli = OllamaSetupHelper.IsOllamaCliInstalled();
        Console.WriteLine($"Ollama CLI      : {(cli ? "found" : "NOT FOUND on PATH")}");
        if (!cli) problems++;

        var probe = await OllamaSetupHelper.ProbeAsync(config.OllamaEndpoint);
        if (probe.Ok)
        {
            Console.WriteLine($"Daemon          : reachable{(probe.WasHealed ? " (URL had trailing slash; auto-healed)" : "")}");
        }
        else
        {
            Console.WriteLine($"Daemon          : UNREACHABLE — {probe.Error ?? "(no detail)"}");
            problems++;
        }

        if (probe.Ok)
        {
            var models = await OllamaSetupHelper.ListModelsAsync(probe.NormalizedUrl);
            Console.WriteLine($"Models pulled   : {models.Count}");
            if (models.Count > 0)
            {
                foreach (var m in models.Take(10))
                    Console.WriteLine($"  • {m}");
                if (models.Count > 10)
                    Console.WriteLine($"  …and {models.Count - 10} more");
            }
            var auth = await OllamaSetupHelper.CheckCloudSignInAsync(probe.NormalizedUrl);
            Console.WriteLine($"Cloud sign-in   : {auth}");
        }

        Console.WriteLine();
        Console.WriteLine(problems == 0
            ? "All checks passed."
            : $"{problems} problem(s) found. Run mandocode and use /setup to fix interactively.");
        return problems == 0 ? 0 : 1;
    }

    static async Task HandleConfigCommandAsync(string[] args)
    {
        if (args.Length == 0 || args[0] == "--help" || args[0] == "-h")
        {
            DisplayConfigHelp();
            return;
        }

        var command = args[0].ToLower();

        switch (command)
        {
            case "show":
            case "view":
                var config = MandoCodeConfig.Load();
                config.Display();
                break;

            case "init":
            case "create":
                var newConfig = MandoCodeConfig.CreateDefault();
                newConfig.Save();
                Console.WriteLine($"✓ Created default configuration at: {MandoCodeConfig.GetDefaultConfigPath()}");
                newConfig.Display();
                break;

            case "set":
                if (args.Length < 3)
                {
                    Console.WriteLine("Usage: mandocode config set <key> <value>");
                    return;
                }
                await SetConfigValueAsync(args[1], args[2]);
                break;

            case "path":
                Console.WriteLine($"Config file: {MandoCodeConfig.GetDefaultConfigPath()}");
                break;

            default:
                Console.WriteLine($"Unknown config command: {command}");
                DisplayConfigHelp();
                break;
        }
    }

    static void DisplayConfigHelp()
    {
        Console.WriteLine("MandoCode Configuration\n");
        Console.WriteLine("Commands:");
        Console.WriteLine("  --config show              - Display current configuration");
        Console.WriteLine("  --config init              - Create default configuration file");
        Console.WriteLine("  --config set <key> <value> - Set a configuration value");
        Console.WriteLine("  --config path              - Show configuration file location");
        Console.WriteLine();
        Console.WriteLine("Available Keys:");
        Console.WriteLine("  • endpoint        - Ollama endpoint URL");
        Console.WriteLine("  • model           - Model name to use");
        Console.WriteLine("  • modelPath       - Path to local model file");
        Console.WriteLine("  • temperature     - Temperature (0.0-1.0)");
        Console.WriteLine("  • maxTokens       - Maximum response tokens");
        Console.WriteLine("  • contextLength   - Local model context window in tokens (2048-262144, 0 = Ollama default; applied when MandoCode starts the daemon)");
        Console.WriteLine("  • modelResponseTimeout - Stall watchdog in seconds per model call (30-1800)");
        Console.WriteLine("  • timeout         - Per-request timeout in minutes (1-60)");
        Console.WriteLine("  • toolBudget      - Tool-result char budget per request (50k-4M)");
        Console.WriteLine("  • autoContinue    - Auto-continue past budget limits (true/false)");
        Console.WriteLine("  • maxContinuations - Max auto-continuations per request (0-10)");
        Console.WriteLine("  • taskPlanning    - Enable/disable task planning (true/false)");
        Console.WriteLine("  • diffApprovals   - Enable/disable diff approval prompts (true/false)");
        Console.WriteLine("  • themeCustomization - Enable/disable terminal theme customization (true/false)");
        Console.WriteLine("  • notifications      - Notify on approvals and long responses (true/false)");
        Console.WriteLine("  • webSearch          - Enable/disable web search capabilities (true/false)");
        Console.WriteLine("  • tavilyKey          - Tavily API key for reliable web search (free at https://app.tavily.com; \"clear\" to remove)");
        Console.WriteLine("  • mcp                - Enable/disable MCP server integration (true/false)");
        Console.WriteLine("  • renderTimeout      - Markdown render timeout in seconds (5-300)");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  mandocode --config show");
        Console.WriteLine("  mandocode --config set endpoint http://localhost:11434");
        Console.WriteLine("  mandocode --config set model glm-5.2:cloud");
        Console.WriteLine("  mandocode --config set temperature 0.5");
    }

    static async Task SetConfigValueAsync(string key, string value)
    {
        var config = MandoCodeConfig.Load();

        // Shared with the in-app /config set command — one switch, one set of key
        // names and validations. ApplyScope is ignored here: nothing is running,
        // so everything simply applies on next launch.
        var result = ConfigKeySetter.TrySet(config, key, value);
        Console.WriteLine(result.Message);

        if (!result.Ok)
        {
            Console.WriteLine("Run 'mandocode --config --help' for available keys");
            return;
        }

        config.Save();

        // Keys that carry a live verification probe (tavilyKey) report it here, after
        // the save — the key stays saved even if the probe fails (user may be offline).
        if (result.PostSetValidation != null)
        {
            Console.WriteLine(await result.PostSetValidation());
        }

        Console.WriteLine($"Configuration saved to: {MandoCodeConfig.GetDefaultConfigPath()}");
    }
}
