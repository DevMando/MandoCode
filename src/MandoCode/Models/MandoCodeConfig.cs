using System.Text.Json;
using System.Text.Json.Serialization;
using MandoCode.Services;

namespace MandoCode.Models;

// Shared serializer options to avoid repeated allocations
internal static class ConfigJsonOptions
{
    internal static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    internal static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true
    };
}

/// <summary>How model responses are streamed. See <see cref="MandoCodeConfig.ResponseStreaming"/>.</summary>
public enum ResponseStreamingMode
{
    /// <summary>Never stream — force the non-streaming path for every model.</summary>
    Off,
    /// <summary>Stream only cloud models; local models stay non-streaming.</summary>
    Cloud,
    /// <summary>Stream every model (default).</summary>
    All
}

/// <summary>
/// Configuration for MandoCode.
/// </summary>
public class MandoCodeConfig
{
    /// <summary>
    /// Canonical list of directories to ignore during file operations.
    /// Referenced by FileSystemPlugin, FileAutocompleteProvider, and CreateDefault().
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultIgnoreDirectories = new[]
    {
        ".git", "node_modules", "bin", "obj", ".vs", ".vscode",
        "packages", "dist", "build", "__pycache__", ".idea", ".claude"
    };

    /// <summary>
    /// Initial cloud recommendation for new configurations. Existing saved models
    /// remain unchanged; setup offers this and other current flash cloud starters.
    /// </summary>
    public const string DefaultCloudModel = "glm-5.3-flash:cloud";

    /// <summary>
    /// True when the tag names an Ollama cloud model. Cloud tags end in "cloud" with a
    /// ':' or '-' separator — "glm-5.2:cloud" but also "qwen3-coder:480b-cloud"
    /// (size variant + "-cloud"). The old scattered Contains(":cloud") checks missed the
    /// "-cloud" form and misclassified those models as local. Single source of truth for
    /// the pickers, onboarding flow, and config display.
    /// </summary>
    public static bool IsCloudModel(string? modelTag) =>
        !string.IsNullOrEmpty(modelTag)
        && (modelTag.TrimEnd().EndsWith(":cloud", StringComparison.OrdinalIgnoreCase)
            || modelTag.TrimEnd().EndsWith("-cloud", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Maps a local model tag to a context window sized for the hardware that choice
    /// implies — the user self-selected the model tier knowing their GPU, so the tag is
    /// the best hardware signal we have without probing VRAM. Returns 0 for cloud models
    /// (context is managed server-side at the model's full window; the local KV cache
    /// setting is irrelevant) so callers know to leave <see cref="ContextLength"/> alone.
    /// Unparseable local tags (mistral, llama3.1) get the safe floor.
    /// </summary>
    public static int RecommendedContextLength(string? modelTag)
    {
        if (IsCloudModel(modelTag)) return 0;
        if (string.IsNullOrEmpty(modelTag)) return 16384;

        // Parse the parameter count from the tag: "qwen3.5:0.8b" → 0.8, "qwen2.5-coder:14b" → 14.
        var afterColon = modelTag.Contains(':') ? modelTag[(modelTag.IndexOf(':') + 1)..] : modelTag;
        var match = System.Text.RegularExpressions.Regex.Match(afterColon, @"^(\d+(?:\.\d+)?)b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success || !double.TryParse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var billions))
            return 16384;

        // KV-cache VRAM grows with both window size and model size; bigger picks imply
        // bigger GPUs, which also covers the larger cache. The floor is 16k, not 8k:
        // sub-3B models have SMALL KV caches (16k costs them well under 1 GB), and 8k
        // proved unusable in practice — the system prompt + tool schemas alone left
        // ~1.5k of conversational room after the compaction reserve, so small models
        // lived in a permanent recap cycle and confabulated the gaps.
        return billions switch
        {
            < 7 => 16384,  // CPU / iGPU through 4-6 GB VRAM tier
            _   => 32768   // 8 GB+ VRAM tier
        };
    }

    /// <summary>
    /// Current config schema version. Bump whenever you add a one-shot migration to
    /// <see cref="Migrate"/>. Configs written before migrations existed lack the
    /// <see cref="ConfigVersion"/> field and deserialize to 0, which triggers every
    /// migration in order.
    /// </summary>
    public const int CurrentConfigVersion = 1;

    // ── Validation ranges (single source of truth) ──
    public const double MinTemperature = 0.0;
    public const double MaxTemperature = 1.0;
    public const int MinMaxTokens = 256;
    public const int MaxMaxTokens = 65536; // 64k — this caps a SINGLE reply (NumPredict), not the context window. Agentic work is chunked across tool calls; no reply legitimately needs more. Old configs saved with larger values are healed by ValidateAndClamp.
    public const int MinRequestTimeoutMinutes = 1;
    public const int MaxRequestTimeoutMinutes = 60;
    public const int MinModelResponseTimeoutSeconds = 30;
    public const int MaxModelResponseTimeoutSeconds = 1800;
    public const long MinToolResultCharBudget = 50_000;
    public const long MaxToolResultCharBudget = 4_000_000;
    public const int MinMaxAutoContinuations = 0;
    public const int MaxMaxAutoContinuations = 10;
    public const int MinMarkdownRenderTimeoutSeconds = 5;
    public const int MaxMarkdownRenderTimeoutSeconds = 300;
    public const int MinContextLength = 2048;
    public const int MaxContextLength = 262144;

    public static bool IsValidTemperature(double value) => value >= MinTemperature && value <= MaxTemperature;
    public static bool IsValidMaxTokens(int value) => value >= MinMaxTokens && value <= MaxMaxTokens;
    public static bool IsValidRequestTimeout(int value) => value >= MinRequestTimeoutMinutes && value <= MaxRequestTimeoutMinutes;
    public static bool IsValidModelResponseTimeout(int value) => value >= MinModelResponseTimeoutSeconds && value <= MaxModelResponseTimeoutSeconds;
    public static bool IsValidToolResultCharBudget(long value) => value >= MinToolResultCharBudget && value <= MaxToolResultCharBudget;
    public static bool IsValidMaxAutoContinuations(int value) => value >= MinMaxAutoContinuations && value <= MaxMaxAutoContinuations;
    public static bool IsValidMarkdownRenderTimeout(int value) => value >= MinMarkdownRenderTimeoutSeconds && value <= MaxMarkdownRenderTimeoutSeconds;
    // 0 is valid: "don't set it — leave Ollama's own default in place".
    public static bool IsValidContextLength(int value) => value == 0 || (value >= MinContextLength && value <= MaxContextLength);

    /// <summary>
    /// Schema version of this config, used to drive one-shot migrations in <see cref="Migrate"/>.
    /// Absent in configs written before migrations existed → deserializes to 0, which triggers
    /// the first migration. Fresh configs from <see cref="CreateDefault"/> are stamped with
    /// <see cref="CurrentConfigVersion"/> so they skip migrations they already satisfy.
    /// </summary>
    [JsonPropertyName("configVersion")]
    public int ConfigVersion { get; set; }

    /// <summary>
    /// Ollama endpoint URL.
    /// </summary>
    [JsonPropertyName("ollamaEndpoint")]
    public string OllamaEndpoint { get; set; } = "http://localhost:11434";

    /// <summary>
    /// Model name to use. If not specified, will be inferred from the model path.
    /// </summary>
    [JsonPropertyName("modelName")]
    public string? ModelName { get; set; }

    /// <summary>Saved model for newly created CLI agents; existing agents retain their own model.</summary>
    [JsonPropertyName("defaultAgentModel")]
    public string? DefaultAgentModel { get; set; }
    [JsonPropertyName("defaultAgentOptions")]
    public Dictionary<string, string>? DefaultAgentOptions { get; set; }

    /// <summary>
    /// Optional display identity for this AI instance — "Blazor" instead of "MandoCode" in the
    /// system prompt. Runtime-only ([JsonIgnore]): it names ONE session, so persisting it to
    /// config.json would wrongly hand every future session the same name. Null (the CLI, and
    /// any host that doesn't set it) keeps the classic MandoCode identity untouched.
    /// Hosts with multiple agents (MandoCode.Desktop tabs) set it on their per-agent clone.
    /// </summary>
    [JsonIgnore]
    public string? AgentName { get; set; }

    /// <summary>Use Desktop-style callsigns for newly created CLI agents; false uses numbers.</summary>
    public bool UseAgentNames { get; set; } = true;
    public bool DimUnfocusedAgents { get; set; } = true;
    public bool ShowTips { get; set; } = true;
    [JsonIgnore] public bool AllowPersistence { get; set; } = true;

    /// <summary>
    /// Optional: Direct path to a local model file (GGUF, etc.)
    /// If specified, this will be used instead of pulling from Ollama registry.
    /// </summary>
    [JsonPropertyName("modelPath")]
    public string? ModelPath { get; set; }

    /// <summary>
    /// Temperature for model responses (0.0 - 1.0).
    /// Lower = more focused, Higher = more creative.
    /// </summary>
    [JsonPropertyName("temperature")]
    public double Temperature { get; set; } = 0.7;

    /// <summary>
    /// Maximum tokens for model responses. Default is 32k — large enough for
    /// multi-file refactors on capable cloud models or 16 GB+ GPUs without forcing
    /// users to think about it on first run. Lower it if local-model latency suffers.
    /// </summary>
    [JsonPropertyName("maxTokens")]
    public int MaxTokens { get; set; } = 32768;

    /// <summary>
    /// Context window (num_ctx / KV-cache size, in tokens) for LOCAL models. Stamped onto
    /// every chat request as options.num_ctx by <c>NumCtxHttpHandler</c>, which outranks
    /// both OLLAMA_CONTEXT_LENGTH and the daemon's own default — it applies from the next
    /// message no matter who started the daemon. (Also still exported as
    /// OLLAMA_CONTEXT_LENGTH when MandoCode launches the daemon itself, so non-MandoCode
    /// clients of that daemon get a sane window too.) Ollama's bare default (~4k) silently
    /// truncates the oldest prompt content — system prompt and earlier file reads — once an
    /// agentic conversation grows, which looks like the model "forgetting" its instructions.
    /// 0 = don't set it; the daemon's own setting governs. Cloud models manage context
    /// server-side and ignore this. NOTE: KV-cache VRAM grows with this value, but going
    /// below 16k starves the conversation — the system prompt + tool schemas consume most
    /// of an 8k window before any chat happens.
    /// </summary>
    [JsonPropertyName("contextLength")]
    public int ContextLength { get; set; } = DefaultContextLength;

    public const int DefaultContextLength = 16384;

    /// <summary>
    /// True once the user picks <see cref="ContextLength"/> themselves (/config, /config set,
    /// --config set). Model switches then leave it alone instead of resizing it to the new
    /// model's tier. "/config set contextLength auto" hands control back.
    /// </summary>
    [JsonPropertyName("contextLengthSetByUser")]
    public bool ContextLengthSetByUser { get; set; }

    public enum ContextWindowChange { Unchanged, Resized, Kept }

    /// <summary>"32k", or "Ollama's default" for 0.</summary>
    public static string ContextLengthLabel(int tokens) => tokens == 0 ? "Ollama's default" : $"{tokens / 1024}k";

    /// <summary>
    /// Sizes <see cref="ContextLength"/> for a model switch. Resizes to the new model's tier only
    /// while the window is still automatic: not set by the user, and still the default or the
    /// previous model's recommendation (the second check covers configs written before
    /// <see cref="ContextLengthSetByUser"/> existed, where a hand-edited value is the only signal).
    /// Returns <see cref="ContextWindowChange.Kept"/> when a different recommendation was skipped
    /// so callers can say so.
    /// </summary>
    public ContextWindowChange ApplyRecommendedContextLength(string? previousModel, string? newModel)
    {
        var recommended = RecommendedContextLength(newModel);
        if (recommended == 0 || recommended == ContextLength) return ContextWindowChange.Unchanged;

        var previousRecommended = RecommendedContextLength(previousModel);
        var automatic = !ContextLengthSetByUser &&
            (ContextLength == DefaultContextLength || (previousRecommended > 0 && ContextLength == previousRecommended));
        if (!automatic) return ContextWindowChange.Kept;

        ContextLength = recommended;
        return ContextWindowChange.Resized;
    }

    /// <summary>
    /// Per-request timeout in minutes. Covers direct chats and each plan step.
    /// Agentic work with many tool calls can take longer than a few minutes — raise this
    /// if the model gets cut off mid-task. Cancel anytime with Ctrl+C.
    /// </summary>
    [JsonPropertyName("requestTimeoutMinutes")]
    public int RequestTimeoutMinutes { get; set; } = 15;

    /// <summary>
    /// Stall watchdog: max seconds a SINGLE model call may run before it's treated as
    /// stalled and cancelled. Bounds the common "local model stops streaming once context
    /// grows" failure so a step recovers in a few minutes instead of waiting out the much
    /// longer <see cref="RequestTimeoutMinutes"/> ceiling. The whole turn (all continuations
    /// and plan steps) is still capped by RequestTimeoutMinutes — keep this default well
    /// BELOW that ceiling (900s at the 15-min default) or the watchdog can never fire first.
    /// Default is 680s: model calls are non-streaming, so the watchdog gets NO signal
    /// during generation and can't tell "healthily generating a long response" from
    /// "hung" — a several-thousand-token reply on a slow provider (~10 tok/s observed
    /// on busy cloud models) legitimately runs several minutes. Observed live: a plan
    /// step composing a large file was killed mid-generation at 180s, and again near
    /// 420s on a big three.js file from a cloud model. Lower this on fast hardware for
    /// snappier stall detection; the real fix is streaming with per-chunk watchdog resets.
    /// You can also cancel any call manually with Esc / Ctrl+C. Existing configs on a
    /// prior shipped default (180 or 420) are migrated up to 680 once — see <see cref="Migrate"/>.
    /// </summary>
    [JsonPropertyName("modelResponseTimeoutSeconds")]
    public int ModelResponseTimeoutSeconds { get; set; } = 680;

    /// <summary>
    /// Controls response streaming. Streaming + buffering resets the stall watchdog on every
    /// chunk so a long-but-healthy generation never false-positives — then assembles a
    /// non-streaming-shaped result so the fallback parser and token tracking are unaffected.
    /// Values:
    ///   - "all"   (default): stream every model. Verified across cloud (glm-5.2) and local —
    ///             structured tool calls (qwen2.5) and text/fallback calls (gemma3) both survive
    ///             streaming intact; see docs/KNOWN_EDGE_CASES.md.
    ///   - "cloud": stream only cloud models (<see cref="IsCloudModel"/>); local stays non-streaming.
    ///   - "off":   never stream — the kill switch, forces the non-streaming path everywhere.
    /// Stored as a string and parsed leniently (<see cref="StreamingMode"/>) so a hand-edited or
    /// unknown value heals to "all" instead of failing the whole config load.
    /// </summary>
    [JsonPropertyName("responseStreaming")]
    public string ResponseStreaming { get; set; } = "all";

    /// <summary>
    /// Parsed form of <see cref="ResponseStreaming"/>. Unknown/empty values fall back to
    /// <see cref="ResponseStreamingMode.All"/> so a typo can't break streaming routing.
    /// </summary>
    [JsonIgnore]
    public ResponseStreamingMode StreamingMode =>
        Enum.TryParse<ResponseStreamingMode>(ResponseStreaming, ignoreCase: true, out var mode)
            ? mode
            : ResponseStreamingMode.All;

    /// <summary>
    /// Total character budget for tool-call results within a single chat turn or plan step.
    /// When exceeded, further tool calls are refused to prevent context-window overflow,
    /// and (if auto-continuation is on) the step restarts with a fresh scope.
    /// ~4 chars per token, so 100,000 chars ≈ 25k tokens of tool results — fits safely
    /// inside even small provider context windows (32k+). Raise this if you're on a
    /// large-context cloud model and want fewer continuations.
    /// </summary>
    [JsonPropertyName("toolResultCharBudget")]
    public long ToolResultCharBudget { get; set; } = 100_000;

    /// <summary>
    /// When true and the tool-result budget is exhausted, the assistant's progress summary
    /// is treated as implicit compaction and the turn auto-continues with a fresh scope —
    /// no "press enter to keep going" step.
    /// </summary>
    [JsonPropertyName("enableAutoContinuation")]
    public bool EnableAutoContinuation { get; set; } = true;

    /// <summary>
    /// Hard cap on how many times a single user request can auto-continue after budget
    /// exhaustion. Prevents runaway loops if the model never converges.
    /// </summary>
    [JsonPropertyName("maxAutoContinuations")]
    public int MaxAutoContinuations { get; set; } = 3;

    /// <summary>
    /// Maximum seconds to spend rendering the final markdown response before falling back
    /// to raw text. Large tool-grounded responses (many tables, many code blocks, MCP output)
    /// can legitimately take 20–60 seconds to render — raise this if you frequently see
    /// "(markdown rendering timed out — showing raw text)".
    /// </summary>
    [JsonPropertyName("markdownRenderTimeoutSeconds")]
    public int MarkdownRenderTimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// Additional directories to ignore when scanning files.
    /// </summary>
    [JsonPropertyName("ignoreDirectories")]
    public List<string> IgnoreDirectories { get; set; } = new();

    /// <summary>
    /// Enable task planning for complex requests.
    /// When enabled, complex requests are broken down into multiple steps.
    /// </summary>
    [JsonPropertyName("enableTaskPlanning")]
    public bool EnableTaskPlanning { get; set; } = true;

    /// <summary>
    /// Enable fallback parsing for function calls output as JSON text.
    /// Some local models output function calls as text instead of proper tool calls.
    /// </summary>
    [JsonPropertyName("enableFallbackFunctionParsing")]
    public bool EnableFallbackFunctionParsing { get; set; } = true;

    /// <summary>
    /// Default deduplication window in seconds for function calls.
    /// Prevents duplicate function invocations within this time window.
    /// </summary>
    [JsonPropertyName("functionDeduplicationWindowSeconds")]
    public int FunctionDeduplicationWindowSeconds { get; set; } = 5;

    /// <summary>
    /// Maximum number of retry attempts for transient errors.
    /// </summary>
    [JsonPropertyName("maxRetryAttempts")]
    public int MaxRetryAttempts { get; set; } = 2;

    /// <summary>
    /// Enable diff approval prompts before file writes.
    /// When enabled, the user sees a diff and must approve changes before they are written.
    /// </summary>
    [JsonPropertyName("enableDiffApprovals")]
    public bool EnableDiffApprovals { get; set; } = true;

    /// <summary>
    /// Notify through the terminal when an approval is waiting or a long response has finished.
    /// </summary>
    [JsonPropertyName("enableNotifications")]
    public bool EnableNotifications { get; set; } = true;

    /// <summary>
    /// Enable token tracking and display.
    /// Shows session token totals and per-operation token costs.
    /// </summary>
    [JsonPropertyName("enableTokenTracking")]
    public bool EnableTokenTracking { get; set; } = true;

    /// <summary>
    /// Enable terminal theme detection and ANSI palette customization.
    /// When enabled, MandoCode detects light/dark theme and applies a curated color palette.
    /// </summary>
    [JsonPropertyName("enableThemeCustomization")]
    public bool EnableThemeCustomization { get; set; } = true;

    /// <summary>
    /// Enable web search and page fetching capabilities.
    /// When enabled, the AI can search the web (Tavily when a key is configured,
    /// DuckDuckGo otherwise) and fetch web pages.
    /// </summary>
    [JsonPropertyName("enableWebSearch")]
    public bool EnableWebSearch { get; set; } = true;

    /// <summary>
    /// Optional Tavily API key for web search. DuckDuckGo's free HTML endpoint
    /// rate-limits and temporarily blocks IPs under normal agentic use; with a key set,
    /// search_web prefers Tavily (an LLM-optimized search API with a free tier) and
    /// keeps DuckDuckGo as the no-key fallback. Stored locally in config.json and only
    /// ever sent to Tavily. The TAVILY_API_KEY environment variable overrides this
    /// without being persisted — see <see cref="GetEffectiveTavilyApiKey"/>.
    /// </summary>
    [JsonPropertyName("tavilyApiKey")]
    public string? TavilyApiKey { get; set; }

    /// <summary>
    /// Resolves the Tavily key to actually use: the TAVILY_API_KEY environment variable
    /// wins over the config value. Deliberately NOT applied via the Program.cs env-override
    /// pattern (which writes into the config object) — a later Save() would persist the
    /// env-provided secret to disk, defeating the point of keeping it out of the file.
    /// Returns null when no key is configured anywhere.
    /// </summary>
    public string? GetEffectiveTavilyApiKey()
    {
        var env = Environment.GetEnvironmentVariable("TAVILY_API_KEY");
        if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
        return string.IsNullOrWhiteSpace(TavilyApiKey) ? null : TavilyApiKey.Trim();
    }

    /// <summary>
    /// Masks an API key for display: "tvly-abc…f2a3". Never show the full key in
    /// /config show, DescribeKeys, or set-confirmation messages.
    /// </summary>
    public static string MaskApiKey(string key)
    {
        var trimmed = key.Trim();
        return trimmed.Length <= 9 ? "****" : $"{trimmed[..5]}…{trimmed[^4..]}";
    }

    /// <summary>
    /// Directory for user-level skills (available in every project).
    /// Defaults to ~/.mandocode/skills. Each skill is a folder containing a SKILL.md file.
    /// </summary>
    [JsonPropertyName("userSkillsDirectory")]
    public string? UserSkillsDirectory { get; set; }

    /// <summary>
    /// Directory for project-level skills (committed to the repo, shared with the team).
    /// Defaults to ./.mandocode/skills relative to the project root. Project skills
    /// override user skills when names collide.
    /// </summary>
    [JsonPropertyName("projectSkillsDirectory")]
    public string? ProjectSkillsDirectory { get; set; }

    /// <summary>
    /// Master switch for MCP (Model Context Protocol) server integration.
    /// When enabled, MandoCode spawns/connects to each entry in <see cref="McpServers"/> at startup
    /// and exposes their tools to the model alongside the built-in plugins.
    /// </summary>
    [JsonPropertyName("enableMcp")]
    public bool EnableMcp { get; set; } = true;

    /// <summary>
    /// MCP servers to connect to at startup, keyed by a short server name.
    /// Shape mirrors Claude Desktop's <c>mcpServers</c> block so users can copy-paste
    /// installation snippets from any MCP server's README without translating.
    /// </summary>
    [JsonPropertyName("mcpServers")]
    public Dictionary<string, McpServerConfig> McpServers { get; set; } = new();

    /// <summary>
    /// External ACP agents (Agent Client Protocol), keyed by a short name. Read only from the user's
    /// own config (<see cref="GetDefaultConfigPath"/>): an entry is a command that runs with the user's
    /// permissions, so it is never taken from a project file or any other path (see <see cref="Load"/>).
    /// </summary>
    [JsonPropertyName("acpAgents")]
    public Dictionary<string, AcpAgentConfig> AcpAgents { get; set; } = new();

    /// <summary>
    /// Music player preferences (volume, genre, autoplay).
    /// </summary>
    [JsonPropertyName("music")]
    public MusicConfig Music { get; set; } = new();

    public const string OllamaStartupAlways = "always";
    public const string OllamaStartupWhenNeeded = "when-needed";
    public const string OllamaStartupAsk = "ask";

    /// <summary>
    /// Whether startup connects to Ollama: "always", "when-needed" or "ask".
    /// Null until the user has answered the question once.
    /// </summary>
    [JsonPropertyName("ollamaStartup")]
    public string? OllamaStartup { get; set; }

    public string DescribeOllamaStartup() => OllamaStartup switch
    {
        OllamaStartupAlways => "Always",
        OllamaStartupWhenNeeded => "When needed",
        OllamaStartupAsk => "Ask every time",
        _ => "Not chosen yet"
    };

    /// <summary>
    /// True once the user has completed (or explicitly skipped) the first-run onboarding
    /// wizard. Stops the wizard from auto-launching on every cold start once the user has
    /// made it through it. Reset to false to re-trigger; users can also re-run it on
    /// demand via the /setup slash command.
    /// </summary>
    [JsonPropertyName("hasCompletedOnboarding")]
    public bool HasCompletedOnboarding { get; set; } = false;

    /// <summary>
    /// Resolves the effective user-skills directory, falling back to ~/.mandocode/skills.
    /// </summary>
    public string GetEffectiveUserSkillsDirectory()
    {
        if (!string.IsNullOrWhiteSpace(UserSkillsDirectory))
            return UserSkillsDirectory;
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".mandocode", "skills");
    }

    /// <summary>
    /// Resolves the effective project-skills directory. If the configured path is relative,
    /// it is resolved against <paramref name="projectRoot"/>. Defaults to ./.mandocode/skills.
    /// </summary>
    public string GetEffectiveProjectSkillsDirectory(string projectRoot)
    {
        var configured = !string.IsNullOrWhiteSpace(ProjectSkillsDirectory)
            ? ProjectSkillsDirectory!
            : Path.Combine(".mandocode", "skills");
        return Path.IsPathRooted(configured) ? configured : Path.Combine(projectRoot, configured);
    }

    /// <summary>
    /// Loads configuration from file, or creates a default one if it doesn't exist.
    /// </summary>
    public static MandoCodeConfig Load(string? configPath = null)
    {
        configPath ??= GetDefaultConfigPath();

        if (File.Exists(configPath))
        {
            try
            {
                var json = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<MandoCodeConfig>(json, ConfigJsonOptions.ReadOptions);
                if (config != null)
                {
                    config.ValidateAndClamp();
                    config.DropAcpAgentsUnlessUserConfig(configPath);
                    // One-shot, version-gated migrations. Persist immediately if anything
                    // changed so the upgrade (and the version stamp) survives even if the
                    // session never otherwise saves.
                    if (config.Migrate())
                        config.Save(configPath);
                    return config;
                }
                return new MandoCodeConfig();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: Failed to load config from {configPath}: {ex.Message}");
                Console.WriteLine("Using default configuration.");
                return new MandoCodeConfig();
            }
        }

        return new MandoCodeConfig();
    }

    /// <summary>
    /// Saves configuration to file.
    /// </summary>
    public void Save(string? configPath = null)
    {
        if (!AllowPersistence) return;
        configPath ??= GetDefaultConfigPath();

        try
        {
            var directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(this, ConfigJsonOptions.WriteOptions);
            File.WriteAllText(configPath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to save config to {configPath}: {ex.Message}");
        }
    }

    /// <summary>
    /// One-shot, version-gated config migrations. Run from <see cref="Load"/> after
    /// deserialization. Each step is guarded so it only touches values the user never
    /// customized (i.e. values still equal to a previously-shipped default), then advances
    /// <see cref="ConfigVersion"/> so it can never re-fire. Returns true if anything changed,
    /// signalling the caller to persist the upgraded config.
    /// </summary>
    public bool Migrate()
    {
        var changed = false;

        // v1: raise the stall-watchdog default. 180 (≤v0.11.0) and 420 (v0.12.0) were both
        // too low for a non-streaming call to finish a large generation on a slow/cloud
        // model — observed killing big file writes mid-stream. Only bump configs still
        // sitting on one of those shipped defaults; a deliberately-chosen value (e.g. 300,
        // 900) is left untouched. Whoever set exactly 180/420 by hand simply gets the safer
        // default — an acceptable, upward-only nudge.
        if (ConfigVersion < 1)
        {
            if (ModelResponseTimeoutSeconds is 180 or 420)
                ModelResponseTimeoutSeconds = 680;
            ConfigVersion = 1;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Validates and clamps numeric config values to safe ranges.
    /// Called after deserialization to guard against corrupted or hand-edited config files.
    /// </summary>
    public void ValidateAndClamp()
    {
        Temperature = Math.Clamp(Temperature, MinTemperature, MaxTemperature);
        MaxTokens = Math.Clamp(MaxTokens, MinMaxTokens, MaxMaxTokens);
        FunctionDeduplicationWindowSeconds = Math.Clamp(FunctionDeduplicationWindowSeconds, 0, 60);
        MaxRetryAttempts = Math.Clamp(MaxRetryAttempts, 0, 10);
        MarkdownRenderTimeoutSeconds = Math.Clamp(MarkdownRenderTimeoutSeconds, MinMarkdownRenderTimeoutSeconds, MaxMarkdownRenderTimeoutSeconds);
        ModelResponseTimeoutSeconds = Math.Clamp(ModelResponseTimeoutSeconds, MinModelResponseTimeoutSeconds, MaxModelResponseTimeoutSeconds);
        RequestTimeoutMinutes = Math.Clamp(RequestTimeoutMinutes, MinRequestTimeoutMinutes, MaxRequestTimeoutMinutes);
        // Heal the streaming token to a canonical value; an unknown/hand-edited entry → "all".
        ResponseStreaming = StreamingMode switch
        {
            ResponseStreamingMode.Off => "off",
            ResponseStreamingMode.Cloud => "cloud",
            _ => "all"
        };
        // 0 stays 0 ("leave Ollama's default alone"); anything else clamps to the valid band.
        if (ContextLength != 0)
            ContextLength = Math.Clamp(ContextLength, MinContextLength, MaxContextLength);
        Music.Volume = Math.Clamp(Music.Volume, 0f, 1f);

        if (string.IsNullOrWhiteSpace(OllamaEndpoint))
            OllamaEndpoint = "http://localhost:11434";

        // Note: we deliberately do NOT trim trailing slashes here — config preserves
        // exactly what the user typed. Heal happens at probe time (OllamaSetupHelper)
        // and only when the as-typed URL actually fails to reach the daemon.

        // Normalize MCP server lookups to case-insensitive — otherwise InputStateMachine's
        // lowercasing of commands ("/mcp tools Solana" → "mcp tools solana") would miss
        // an entry the user originally saved with capital letters. System.Text.Json
        // deserializes into a default (case-sensitive) dict regardless of the property's
        // initializer, so we rebuild here once rather than at every lookup site.
        //
        // Edge case: user hand-edits config.json with both "Solana" and "solana". The default
        // ctor that takes an IDictionary + comparer would throw on the collision, which the
        // outer Load() swallows → silent empty-config disaster. Rebuild manually, keep the
        // first occurrence, and warn loudly so the user can fix the JSON before a subsequent
        // Save() permanently drops the second entry.
        if (McpServers.Comparer != StringComparer.OrdinalIgnoreCase)
        {
            var rebuilt = new Dictionary<string, McpServerConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in McpServers)
            {
                if (!rebuilt.TryAdd(key, value))
                {
                    var keptKey = rebuilt.Keys.First(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
                    Console.WriteLine($"Warning: mcpServers entry '{key}' collides with '{keptKey}' (names are case-insensitive). Keeping '{keptKey}', ignoring '{key}'. Remove or rename one in {GetDefaultConfigPath()} before saving — otherwise the dropped entry is lost on next write.");
                }
            }
            McpServers = rebuilt;
        }

        NormalizeAcpAgents();
    }

    private void NormalizeAcpAgents()
    {
        var rebuilt = new Dictionary<string, AcpAgentConfig>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in AcpAgents ?? new())
        {
            if (value is null)
                continue;

            if (!rebuilt.TryAdd(key, value))
            {
                var keptKey = rebuilt.Keys.First(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
                Console.WriteLine($"Warning: acpAgents entry '{key}' collides with '{keptKey}' (names are case-insensitive). Keeping '{keptKey}', ignoring '{key}'. Remove or rename one in {GetDefaultConfigPath()} before saving — otherwise the dropped entry is lost on next write.");
                continue;
            }

            value.Args ??= new();
            value.Env ??= new();
            value.StartupTimeoutSeconds = Math.Clamp(value.StartupTimeoutSeconds, 5, 300);
        }

        AcpAgents = rebuilt;
    }

    /// <summary>
    /// <c>acpAgents</c> entries launch programs, so they are honoured only when this config came from the
    /// user's own config file. Anything loaded from another path has them dropped (with a warning).
    /// </summary>
    private void DropAcpAgentsUnlessUserConfig(string configPath)
    {
        if (AcpAgents.Count == 0 || IsUserConfigPath(configPath))
            return;

        Console.WriteLine($"Warning: ignoring 'acpAgents' in {configPath}: ACP agents are only read from {GetDefaultConfigPath()}.");
        AcpAgents = new Dictionary<string, AcpAgentConfig>(StringComparer.OrdinalIgnoreCase);
    }

    internal static bool IsUserConfigPath(string configPath)
    {
        try
        {
            return string.Equals(Path.GetFullPath(configPath), Path.GetFullPath(GetDefaultConfigPath()),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// Gets the effective model name (from ModelName or inferred from ModelPath).
    /// </summary>
    public string GetEffectiveModelName()
    {
        // Prefer explicit ModelName if provided
        if (!string.IsNullOrWhiteSpace(ModelName))
            return ModelName;

        // Fall back to extracting name from ModelPath
        if (!string.IsNullOrWhiteSpace(ModelPath))
        {
            var fileName = Path.GetFileNameWithoutExtension(ModelPath);
            return fileName;
        }

        // Final fallback to default model with tool support
        return DefaultCloudModel;
    }

    /// <summary>
    /// Gets the default config file path.
    /// </summary>
    public static string GetDefaultConfigPath()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".mandocode", "config.json");
    }

    /// <summary>
    /// Checks if this is the first run (no config file exists).
    /// </summary>
    public static bool IsFirstRun()
    {
        return !File.Exists(GetDefaultConfigPath());
    }

    /// <summary>
    /// Creates a default configuration file.
    /// </summary>
    public static MandoCodeConfig CreateDefault()
    {
        return new MandoCodeConfig
        {
            ConfigVersion = CurrentConfigVersion,
            OllamaEndpoint = "http://localhost:11434",
            ModelName = DefaultCloudModel,
            Temperature = 0.7,
            MaxTokens = 32768,
            ContextLength = DefaultContextLength,
            RequestTimeoutMinutes = 15,
            ModelResponseTimeoutSeconds = 680,
            ResponseStreaming = "all",
            ToolResultCharBudget = 100_000,
            EnableAutoContinuation = true,
            MaxAutoContinuations = 3,
            IgnoreDirectories = new List<string>(DefaultIgnoreDirectories),
            EnableTaskPlanning = true
        };
    }

    /// <summary>
    /// Displays the current configuration.
    /// </summary>
    public void Display()
    {
        Console.WriteLine("Current Configuration:");
        Console.WriteLine($"  Ollama Endpoint: {OllamaEndpoint}");
        Console.WriteLine($"  Connect to Ollama on startup: {DescribeOllamaStartup()}");
        var modelBase = GetEffectiveModelName().Split(':')[0];
        var modelLink = FileLinkHelper.Hyperlink($"https://ollama.com/library/{modelBase}", GetEffectiveModelName());
        Console.WriteLine($"  Model Name: {modelLink}");
        if (!string.IsNullOrWhiteSpace(ModelPath))
        {
            Console.WriteLine($"  Model Path: {ModelPath}");
        }
        Console.WriteLine($"  Temperature: {Temperature}");
        Console.WriteLine($"  Max Tokens: {MaxTokens} (max response length)");
        Console.WriteLine(IsCloudModel(GetEffectiveModelName())
            ? "  Context Length: managed by Ollama cloud (model default)"
            : $"  Context Length: {(ContextLength == 0 ? "Ollama default" : $"{ContextLength:N0} tokens")} (local models, sent with every request)");
        Console.WriteLine($"  Request Timeout: {RequestTimeoutMinutes} min");
        Console.WriteLine($"  Model Response Timeout: {ModelResponseTimeoutSeconds}s (per model call — stall watchdog)");
        var streamingDesc = StreamingMode switch
        {
            ResponseStreamingMode.All => "all models (buffered, watchdog heartbeat)",
            ResponseStreamingMode.Cloud => "cloud models only (buffered, watchdog heartbeat)",
            _ => "off (non-streaming everywhere)"
        };
        Console.WriteLine($"  Response Streaming: {streamingDesc}");
        Console.WriteLine($"  Tool Result Budget: {ToolResultCharBudget:N0} chars (~{ToolResultCharBudget / 4:N0} tokens)");
        Console.WriteLine($"  Auto-Continuation: {(EnableAutoContinuation ? $"Enabled (max {MaxAutoContinuations})" : "Disabled")}");
        Console.WriteLine($"  Markdown Render Timeout: {MarkdownRenderTimeoutSeconds}s");
        if (IgnoreDirectories.Any())
        {
            Console.WriteLine($"  Ignore Directories: {string.Join(", ", IgnoreDirectories)}");
        }
        Console.WriteLine($"  Task Planning: {(EnableTaskPlanning ? "Enabled" : "Disabled")}");
        Console.WriteLine($"  Diff Approvals: {(EnableDiffApprovals ? "Enabled" : "Disabled")}");
        Console.WriteLine($"  Notifications: {(EnableNotifications ? "Enabled" : "Disabled")}");
        Console.WriteLine($"  Token Tracking: {(EnableTokenTracking ? "Enabled" : "Disabled")}");
        Console.WriteLine($"  Fallback Function Parsing: {(EnableFallbackFunctionParsing ? "Enabled" : "Disabled")}");
        Console.WriteLine($"  Deduplication Window: {FunctionDeduplicationWindowSeconds}s");
        Console.WriteLine($"  Max Retry Attempts: {MaxRetryAttempts}");
        Console.WriteLine($"  Theme Customization: {(EnableThemeCustomization ? "Enabled" : "Disabled")}");
        var tavilyKey = GetEffectiveTavilyApiKey();
        Console.WriteLine($"  Web Search: {(EnableWebSearch
            ? tavilyKey != null
                ? $"Enabled — Tavily ({MaskApiKey(tavilyKey)}), DuckDuckGo fallback"
                : "Enabled — DuckDuckGo only (set tavilyKey for more reliable search)"
            : "Disabled")}");
        Console.WriteLine($"  MCP: {(EnableMcp ? $"Enabled ({McpServers.Count(kv => !kv.Value.Disabled)} active / {McpServers.Count} configured)" : "Disabled")}");
        Console.WriteLine($"  Music Volume: {(int)(Music.Volume * 100)}%  Genre: {Music.Genre}");
        Console.WriteLine($"  Config File: {GetDefaultConfigPath()}");
    }
}

/// <summary>
/// Per-server MCP configuration. Shape is a superset of Claude Desktop's <c>mcpServers</c>
/// entry: stdio servers populate <see cref="Command"/> (+ <see cref="Args"/>, <see cref="Env"/>);
/// remote HTTP servers populate <see cref="Url"/>. MandoCode-only extensions
/// (<see cref="Disabled"/>, <see cref="AutoApprove"/>, <see cref="Headers"/>) are additive — other
/// clients ignore unknown fields, so a single config file stays portable.
/// </summary>
public class McpServerConfig
{
    /// <summary>
    /// Executable for stdio servers (e.g. <c>npx</c>, <c>uvx</c>, an absolute binary path).
    /// Leave empty for HTTP servers — <see cref="Url"/> is the discriminator.
    /// </summary>
    [JsonPropertyName("command")]
    public string? Command { get; set; }

    /// <summary>Arguments passed to <see cref="Command"/>.</summary>
    [JsonPropertyName("args")]
    public List<string> Args { get; set; } = new();

    /// <summary>Environment variables injected into the child process.</summary>
    [JsonPropertyName("env")]
    public Dictionary<string, string> Env { get; set; } = new();

    /// <summary>URL of a remote MCP server over HTTP/SSE (e.g. <c>https://mcp.solana.com/mcp</c>).</summary>
    [JsonPropertyName("url")]
    public string? Url { get; set; }

    /// <summary>Optional transport hint (<c>"stdio"</c> or <c>"http"</c>). Usually inferred from presence of Command vs Url.</summary>
    [JsonPropertyName("transport")]
    public string? Transport { get; set; }

    /// <summary>
    /// Extra HTTP headers for remote servers — typically <c>Authorization: Bearer …</c> for
    /// servers that accept static tokens (GitHub, Supabase, etc.). Ignored for stdio servers.
    /// </summary>
    [JsonPropertyName("headers")]
    public Dictionary<string, string> Headers { get; set; } = new();

    /// <summary>When true, the server is defined in config but not started — handy for temporarily muting a noisy server.</summary>
    [JsonPropertyName("disabled")]
    public bool Disabled { get; set; }

    /// <summary>
    /// Tool names auto-approved without prompting. First-time calls to tools not in this
    /// list prompt the user once per session.
    /// </summary>
    [JsonPropertyName("autoApprove")]
    public List<string> AutoApprove { get; set; } = new();

    /// <summary>True when this entry describes a remote HTTP server rather than a local stdio one.</summary>
    [JsonIgnore]
    public bool IsHttp =>
        !string.IsNullOrWhiteSpace(Url) ||
        string.Equals(Transport, "http", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Transport, "sse", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// One external ACP agent. <see cref="Command"/> must resolve to a native executable; Node adapters are
/// run as <c>node</c> with the absolute script path as the first argument (never through <c>npx</c>).
/// </summary>
public class AcpAgentConfig
{
    /// <summary>Offer host-managed command terminals through ACP v1 and the built-in MCP bridge.</summary>
    [JsonPropertyName("clientTerminals")]
    public bool ClientTerminals { get; set; } = true;

    /// <summary>Expose MandoCode collaboration and saved snapshots to this ACP agent.</summary>
    [JsonPropertyName("mandoCodeMcp")]
    public bool MandoCodeMcp { get; set; } = true;

    [JsonPropertyName("command")]
    public string Command { get; set; } = "";

    [JsonPropertyName("args")]
    public List<string> Args { get; set; } = new();

    /// <summary>Environment variables added to the agent's environment (they win over inherited ones).</summary>
    [JsonPropertyName("env")]
    public Dictionary<string, string> Env { get; set; } = new();

    [JsonPropertyName("disabled")]
    public bool Disabled { get; set; }

    /// <summary>Pass <c>ANTHROPIC_API_KEY</c> through to the agent. Off by default.</summary>
    [JsonPropertyName("passAnthropicApiKey")]
    public bool PassAnthropicApiKey { get; set; }

    [JsonPropertyName("startupTimeoutSeconds")]
    public int StartupTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// The session mode to switch to right after <c>session/new</c>. Unset means <c>default</c> (some agents, such as
    /// the Claude Code adapter, can start in a more permissive mode). Not part of the trust hash: it changes what the
    /// agent is allowed to ask for, not what program runs.
    /// </summary>
    [JsonPropertyName("startMode")]
    public string? StartMode { get; set; }

    /// <summary>Shown when the agent reports it is not signed in (for example <c>claude auth login</c>).</summary>
    [JsonPropertyName("authHint")]
    public string? AuthHint { get; set; }

    /// <summary>
    /// Write a message trace (direction, method, id, size, time; never content) to a log file, to see what an agent
    /// really calls. Off by default; the <c>MANDOCODE_ACP_TRACE</c> environment variable turns it on for all agents.
    /// Not part of the trust hash.
    /// </summary>
    [JsonPropertyName("trace")]
    public bool Trace { get; set; }
}
