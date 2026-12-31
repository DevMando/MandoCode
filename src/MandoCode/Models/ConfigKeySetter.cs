namespace MandoCode.Models;

/// <summary>
/// Single implementation behind both the CLI (`mandocode --config set`) and the in-app
/// `/config set` command, so key names, aliases, and validation can never drift apart.
/// (They already had: the stall-watchdog error recommended `--config set
/// modelResponseTimeout 300` for months while the CLI had no such key.)
/// Returns the outcome instead of printing — each entry point renders it its own way.
/// </summary>
public static class ConfigKeySetter
{
    /// <summary>
    /// When a successful set actually takes effect. The in-app command uses this to
    /// apply changes (kernel rebuild) or set expectations (restart-scoped keys);
    /// the CLI ignores it — nothing is running, everything applies on next launch.
    /// </summary>
    public enum ApplyScope
    {
        /// <summary>Read fresh every turn — live as soon as it's saved.</summary>
        Immediate,
        /// <summary>Baked into the kernel/settings at build time — rebuild applies it without losing history.</summary>
        KernelRebuild,
        /// <summary>Wired at app startup — needs a MandoCode restart.</summary>
        AppRestart,
        /// <summary>Applied when MandoCode (re)starts the Ollama daemon. No key uses this
        /// since contextLength moved to per-request num_ctx; kept for hosts that switch on it.</summary>
        DaemonRestart
    }

    /// <param name="PostSetValidation">
    /// Optional async check the caller runs AFTER saving (e.g. a live Tavily API probe
    /// for tavilyKey) and prints the returned message. Lives on the result rather than
    /// inside TrySet so the setter stays synchronous and shared between the CLI and the
    /// in-app command; the save is never gated on it — the user may simply be offline.
    /// </param>
    public sealed record SetResult(bool Ok, string Message, ApplyScope Scope = ApplyScope.Immediate, Func<Task<string>>? PostSetValidation = null);

    private static SetResult Fail(string message) => new(false, message);

    public static SetResult TrySet(MandoCodeConfig config, string key, string value)
    {
        var result = TrySetCore(config, key, value);
        if (result.Ok && config.DefaultAgentOptions is not null)
        {
            var canonical = key.ToLowerInvariant() switch
            {
                "contextwindow" or "numctx" => "contextLength",
                "responsestreaming" => "streaming",
                "enablediffapprovals" => "diffApprovals",
                "autocontinuation" or "enableautocontinuation" => "autoContinue",
                "maxautocontinuations" => "maxContinuations",
                "requesttimeout" or "requesttimeoutminutes" => "timeout",
                "modelresponsetimeoutseconds" or "watchdog" => "modelResponseTimeout",
                "toolresultbudget" or "toolresultcharbudget" => "toolBudget",
                "markdownrendertimeout" or "markdownrendertimeoutseconds" => "renderTimeout",
                "enablewebsearch" => "webSearch",
                "enablemcp" => "mcp",
                _ => key
            };
            var setting = MandoCode.Services.AgentSettingsDraft.Fields.FirstOrDefault(item => item.Key.Equals(canonical, StringComparison.OrdinalIgnoreCase));
            if (setting is not null) config.DefaultAgentOptions[setting.Key] = setting.Read(config);
        }
        if (result.Ok && key.ToLowerInvariant() is "model" or "modelname") config.DefaultAgentModel = config.GetEffectiveModelName();
        return result;
    }

    private static SetResult TrySetCore(MandoCodeConfig config, string key, string value)
    {
        switch (key.ToLowerInvariant())
        {
            case "showtips":
                var tips = value.Trim().ToLowerInvariant();
                if (tips is not ("on" or "off" or "true" or "false"))
                    return Fail("Error: showTips must be on or off.");
                config.ShowTips = tips is "on" or "true";
                return new(true, $"✓ Tips {(config.ShowTips ? "on" : "off")}");
            case "dimunfocusedagents":
                var dim = value.Trim().ToLowerInvariant();
                if (dim is not ("on" or "off" or "true" or "false"))
                    return Fail("Error: dimUnfocusedAgents must be on or off.");
                config.DimUnfocusedAgents = dim is "on" or "true";
                return new(true, $"✓ Unfocused agent dimming {(config.DimUnfocusedAgents ? "on" : "off")}");
            case "agentnaming":
                if (value.Trim().ToLowerInvariant() is not ("names" or "numbers"))
                    return Fail("Error: agentNaming must be names or numbers.");
                config.UseAgentNames = value.Trim().Equals("names", StringComparison.OrdinalIgnoreCase);
                return new(true, $"✓ Agent naming: {(config.UseAgentNames ? "names" : "numbers")} (new agents only; existing names stay unchanged)");

            case "endpoint":
            case "ollamaendpoint":
                config.OllamaEndpoint = value;
                return new(true, $"✓ Set Ollama endpoint to: {value}", ApplyScope.KernelRebuild);

            case "model":
            case "modelname":
                config.ModelName = value;
                return new(true, $"✓ Set model to: {value}", ApplyScope.KernelRebuild);

            case "modelpath":
                config.ModelPath = value;
                return new(true, $"✓ Set model path to: {value}", ApplyScope.KernelRebuild);

            case "temperature":
                if (double.TryParse(value, out var temp) && MandoCodeConfig.IsValidTemperature(temp))
                {
                    config.Temperature = temp;
                    return new(true, $"✓ Set temperature to: {temp}", ApplyScope.KernelRebuild);
                }
                return Fail($"Error: Temperature must be a number between {MandoCodeConfig.MinTemperature} and {MandoCodeConfig.MaxTemperature}");

            case "maxtokens":
                if (int.TryParse(value, out var tokens) && MandoCodeConfig.IsValidMaxTokens(tokens))
                {
                    config.MaxTokens = tokens;
                    return new(true, $"✓ Set max response tokens to: {tokens}", ApplyScope.KernelRebuild);
                }
                return Fail($"Error: Max tokens must be between {MandoCodeConfig.MinMaxTokens} and {MandoCodeConfig.MaxMaxTokens}");

            case "contextlength":
            case "contextwindow":
            case "numctx":
                if (value.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    config.ContextLengthSetByUser = false;
                    var recommended = MandoCodeConfig.RecommendedContextLength(config.GetEffectiveModelName());
                    if (recommended > 0) config.ContextLength = recommended;
                    return new(true, recommended > 0
                        ? $"✓ Context window is automatic again: {recommended:N0} tokens for this model, resized when you switch models"
                        : "✓ Context window is automatic again (this cloud model manages its own)", ApplyScope.Immediate);
                }
                if (int.TryParse(value, out var ctxLen) && MandoCodeConfig.IsValidContextLength(ctxLen))
                {
                    config.ContextLength = ctxLen;
                    config.ContextLengthSetByUser = true;
                    var msg = ctxLen == 0
                        ? "✓ Context length cleared — Ollama's own default applies"
                        : $"✓ Set local context window to: {ctxLen:N0} tokens";
                    return new(true, msg + "\n  Sent with every request as num_ctx — applies from your next message, no restart needed.", ApplyScope.Immediate);
                }
                return Fail($"Error: Context length must be auto, 0 (Ollama default), or between {MandoCodeConfig.MinContextLength:N0} and {MandoCodeConfig.MaxContextLength:N0} tokens");

            case "modelresponsetimeout":
            case "modelresponsetimeoutseconds":
            case "watchdog":
                if (int.TryParse(value, out var stallSecs) && MandoCodeConfig.IsValidModelResponseTimeout(stallSecs))
                {
                    config.ModelResponseTimeoutSeconds = stallSecs;
                    return new(true, $"✓ Set stall watchdog to: {stallSecs}s per model call");
                }
                return Fail($"Error: Stall watchdog must be between {MandoCodeConfig.MinModelResponseTimeoutSeconds} and {MandoCodeConfig.MaxModelResponseTimeoutSeconds} seconds");

            case "autocontinue":
            case "autocontinuation":
            case "enableautocontinuation":
                if (bool.TryParse(value, out var enableAutoCont))
                {
                    config.EnableAutoContinuation = enableAutoCont;
                    return new(true, $"✓ Auto-continuation {(enableAutoCont ? "enabled" : "disabled")}");
                }
                return Fail("Error: Value must be 'true' or 'false'");

            case "maxcontinuations":
            case "maxautocontinuations":
                if (int.TryParse(value, out var maxCont) && MandoCodeConfig.IsValidMaxAutoContinuations(maxCont))
                {
                    config.MaxAutoContinuations = maxCont;
                    return new(true, $"✓ Max auto-continuations set to: {maxCont}");
                }
                return Fail($"Error: Max continuations must be between {MandoCodeConfig.MinMaxAutoContinuations} and {MandoCodeConfig.MaxMaxAutoContinuations}");

            case "toolbudget":
            case "toolresultbudget":
            case "toolresultcharbudget":
                if (long.TryParse(value, out var budget) && MandoCodeConfig.IsValidToolResultCharBudget(budget))
                {
                    config.ToolResultCharBudget = budget;
                    return new(true, $"✓ Set tool-result budget to: {budget:N0} chars (~{budget / 4:N0} tokens)", ApplyScope.KernelRebuild);
                }
                return Fail($"Error: Tool-result budget must be between {MandoCodeConfig.MinToolResultCharBudget:N0} and {MandoCodeConfig.MaxToolResultCharBudget:N0} chars");

            case "timeout":
            case "requesttimeout":
            case "requesttimeoutminutes":
                if (int.TryParse(value, out var timeout) && MandoCodeConfig.IsValidRequestTimeout(timeout))
                {
                    config.RequestTimeoutMinutes = timeout;
                    return new(true, $"✓ Set request timeout to: {timeout} min");
                }
                return Fail($"Error: Timeout must be between {MandoCodeConfig.MinRequestTimeoutMinutes} and {MandoCodeConfig.MaxRequestTimeoutMinutes} minutes");

            case "taskplanning":
            case "enabletaskplanning":
                if (bool.TryParse(value, out var enablePlanning))
                {
                    config.EnableTaskPlanning = enablePlanning;
                    return new(true, $"✓ Task planning {(enablePlanning ? "enabled" : "disabled")}", ApplyScope.KernelRebuild);
                }
                return Fail("Error: Value must be 'true' or 'false'");

            case "planner":
            case "plannerengine":
                return Fail("Error: The workflow planner is always enabled and cannot be changed.");

            case "streaming":
            case "responsestreaming":
                var streamMode = value.Trim().ToLowerInvariant();
                // Friendly aliases for the old bool: true → all, false → off.
                if (streamMode == "true") streamMode = "all";
                else if (streamMode == "false") streamMode = "off";
                if (streamMode is "off" or "cloud" or "all")
                {
                    config.ResponseStreaming = streamMode;
                    // Read fresh per call in AIService.InvokeChatAsync — no rebuild needed.
                    var streamDesc = streamMode switch { "all" => "all models", "cloud" => "cloud models only", _ => "disabled" };
                    return new(true, $"✓ Response streaming: {streamMode} ({streamDesc})");
                }
                return Fail("Error: streaming must be 'off', 'cloud', or 'all'");

            case "diffapprovals":
            case "enablediffapprovals":
                if (bool.TryParse(value, out var enableDiff))
                {
                    config.EnableDiffApprovals = enableDiff;
                    return new(true, $"✓ Diff approvals {(enableDiff ? "enabled" : "disabled")}", ApplyScope.AppRestart);
                }
                return Fail("Error: Value must be 'true' or 'false'");

            case "notifications":
            case "enablenotifications":
                if (bool.TryParse(value, out var enableNotifications))
                {
                    config.EnableNotifications = enableNotifications;
                    return new(true, $"✓ Notifications {(enableNotifications ? "enabled" : "disabled")}");
                }
                return Fail("Error: Value must be 'true' or 'false'");

            case "ollamastartup":
                var startup = value.Trim().ToLowerInvariant();
                if (startup is MandoCodeConfig.OllamaStartupAlways or MandoCodeConfig.OllamaStartupWhenNeeded or MandoCodeConfig.OllamaStartupAsk)
                {
                    config.OllamaStartup = startup;
                    return new(true, $"✓ Connect to Ollama on startup: {config.DescribeOllamaStartup()}", ApplyScope.AppRestart);
                }
                return Fail("Error: ollamaStartup must be 'always', 'when-needed', or 'ask'");

            case "themecustomization":
            case "enablethemecustomization":
                if (bool.TryParse(value, out var enableTheme))
                {
                    config.EnableThemeCustomization = enableTheme;
                    return new(true, $"✓ Theme customization {(enableTheme ? "enabled" : "disabled")}", ApplyScope.AppRestart);
                }
                return Fail("Error: Value must be 'true' or 'false'");

            case "websearch":
            case "enablewebsearch":
                if (bool.TryParse(value, out var enableWebSearch))
                {
                    config.EnableWebSearch = enableWebSearch;
                    return new(true, $"✓ Web search {(enableWebSearch ? "enabled" : "disabled")}", ApplyScope.KernelRebuild);
                }
                return Fail("Error: Value must be 'true' or 'false'");

            case "rendertimeout":
            case "markdownrendertimeout":
            case "markdownrendertimeoutseconds":
                if (int.TryParse(value, out var renderTimeout) && MandoCodeConfig.IsValidMarkdownRenderTimeout(renderTimeout))
                {
                    config.MarkdownRenderTimeoutSeconds = renderTimeout;
                    return new(true, $"✓ Set markdown render timeout to: {renderTimeout}s");
                }
                return Fail($"Error: Render timeout must be between {MandoCodeConfig.MinMarkdownRenderTimeoutSeconds} and {MandoCodeConfig.MaxMarkdownRenderTimeoutSeconds} seconds");

            case "tavilykey":
            case "tavily":
            case "tavilyapikey":
                if (string.IsNullOrWhiteSpace(value) ||
                    value.Equals("clear", StringComparison.OrdinalIgnoreCase) ||
                    value.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    config.TavilyApiKey = null;
                    return new(true, "✓ Tavily API key cleared — web search falls back to DuckDuckGo", ApplyScope.KernelRebuild);
                }
                var tavilyKey = value.Trim();
                config.TavilyApiKey = tavilyKey;
                var tavilyMsg = $"✓ Tavily API key saved ({MandoCodeConfig.MaskApiKey(tavilyKey)}) — web search now prefers Tavily, with DuckDuckGo as fallback";
                if (!tavilyKey.StartsWith("tvly-", StringComparison.OrdinalIgnoreCase))
                    tavilyMsg += "\n  Note: Tavily keys normally start with \"tvly-\" — double-check yours if verification fails.";
                return new(true, tavilyMsg, ApplyScope.KernelRebuild,
                    PostSetValidation: () => Plugins.WebSearchPlugin.ValidateTavilyKeyAsync(tavilyKey));

            case "mcp":
            case "enablemcp":
                if (bool.TryParse(value, out var enableMcp))
                {
                    config.EnableMcp = enableMcp;
                    var mcpMsg = $"✓ MCP {(enableMcp ? "enabled" : "disabled")}";
                    if (enableMcp && config.McpServers.Count == 0)
                        mcpMsg += $"\n  Edit {MandoCodeConfig.GetDefaultConfigPath()} to add servers under \"mcpServers\".";
                    return new(true, mcpMsg, ApplyScope.KernelRebuild);
                }
                return Fail("Error: Value must be 'true' or 'false'");

            default:
                return Fail($"Unknown configuration key: {key}");
        }
    }

    /// <summary>
    /// One line per key with its current value — the usage/"menu" output for
    /// `/config set` with no arguments. A menu of real values beats named presets:
    /// it shows the user where they are, not where we guess they should be.
    /// </summary>
    public static string DescribeKeys(MandoCodeConfig config) =>
        $"""
        dimUnfocusedAgents   {config.DimUnfocusedAgents}  (on/off; grayscale background agents)
        showTips             {config.ShowTips}  (on/off; helpful CLI tips)
        agentNaming          {(config.UseAgentNames ? "names" : "numbers")}  (names = unique Desktop callsigns, default; numbers = Agent 1, Agent 2; new agents only)
        model                {config.GetEffectiveModelName()}
        endpoint             {config.OllamaEndpoint}
        ollamaStartup        {config.OllamaStartup ?? "not chosen"}  (always / when-needed / ask — whether startup connects to Ollama)
        temperature          {config.Temperature}  (0.0-1.0)
        maxTokens            {config.MaxTokens}  (max response length, {MandoCodeConfig.MinMaxTokens}-{MandoCodeConfig.MaxMaxTokens})
        contextLength        {(config.ContextLength == 0 ? "Ollama default" : config.ContextLength.ToString())}{(config.ContextLengthSetByUser ? "" : " auto")}  (local window: auto, 0, or {MandoCodeConfig.MinContextLength}-{MandoCodeConfig.MaxContextLength}; auto resizes when you switch models)
        modelResponseTimeout {config.ModelResponseTimeoutSeconds}s  (stall watchdog, {MandoCodeConfig.MinModelResponseTimeoutSeconds}-{MandoCodeConfig.MaxModelResponseTimeoutSeconds})
        streaming            {config.ResponseStreaming}  (off / cloud / all — which models stream w/ watchdog heartbeat)
        timeout              {config.RequestTimeoutMinutes} min  (per-request ceiling, {MandoCodeConfig.MinRequestTimeoutMinutes}-{MandoCodeConfig.MaxRequestTimeoutMinutes})
        toolBudget           {config.ToolResultCharBudget:N0} chars  ({MandoCodeConfig.MinToolResultCharBudget:N0}-{MandoCodeConfig.MaxToolResultCharBudget:N0})
        autoContinue         {config.EnableAutoContinuation}
        maxContinuations     {config.MaxAutoContinuations}  ({MandoCodeConfig.MinMaxAutoContinuations}-{MandoCodeConfig.MaxMaxAutoContinuations})
        renderTimeout        {config.MarkdownRenderTimeoutSeconds}s  ({MandoCodeConfig.MinMarkdownRenderTimeoutSeconds}-{MandoCodeConfig.MaxMarkdownRenderTimeoutSeconds})
        taskPlanning         {config.EnableTaskPlanning}
        diffApprovals        {config.EnableDiffApprovals}
        webSearch            {config.EnableWebSearch}
        tavilyKey            {(string.IsNullOrWhiteSpace(config.TavilyApiKey) ? "not set" : MandoCodeConfig.MaskApiKey(config.TavilyApiKey))}  (Tavily API key for reliable web search — free at https://app.tavily.com; "clear" to remove)
        mcp                  {config.EnableMcp}
        themeCustomization   {config.EnableThemeCustomization}
        notifications        {config.EnableNotifications}  (terminal notification for approvals and long responses)
        """;
}
