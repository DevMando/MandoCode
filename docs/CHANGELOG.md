# Changelog

All notable changes to MandoCode will be documented in this file.

## Unreleased

## [0.18.0] - 2026-12-31

**No more frozen long chats.** Agents keep updating however long the conversation gets, without resizing the terminal, and long chats stay as fast as short ones.

> **RazorConsole 1.0 prerelease (alpha).** To fix the frozen-chat bug, MandoCode now uses `RazorConsole.Core 1.0.0-alpha.20261218-201528`, a nightly prerelease. The latest stable release, 0.7.0, can drop a screen update when drawing takes longer than 100 ms; the fix exists only in 1.0, which has no stable release yet. RazorConsole is bundled in the MandoCode package, so there is nothing extra to install, and the version is pinned. MandoCode will move to stable RazorConsole 1.0 when it is released ([#176](https://github.com/DevMando/MandoCode/issues/176)).

**Special thanks** to **[@TeseySTD](https://github.com/TeseySTD)** for prompt recall ([#164](https://github.com/DevMando/MandoCode/pull/164)), the setup, approval and `/help` fixes ([#171](https://github.com/DevMando/MandoCode/pull/171)), and the Ollama startup choice ([#172](https://github.com/DevMando/MandoCode/pull/172)).

- Keep the chat updating during long conversations without resizing the terminal (#174). MandoCode now uses a RazorConsole 1.0 prerelease (alpha), whose renderer always shows the newest screen instead of dropping an update when a paint is still in progress, and scrolls the conversation in its layout engine without re-rendering it.
- Keep long conversations responsive. Finished messages are measured once instead of on every update, so a chat with thousands of messages updates about as quickly as a short one, and resizing re-measures older messages a few at a time without moving the text you are reading.
- Keep the model chosen in guided setup after a restart. Setup now saves it as the default for new agents, as its last screen says; before, the next launch went back to the built-in cloud model. If your header shows a model you did not choose, pick yours once with `/model`.
- Press Esc to deny a file write, deletion, command or MCP tool. Typing while an approval is open now moves the selection off Approve, to new instructions where offered and otherwise to Deny, so Enter after a typed message no longer approves it.
- Show `/help` from its first command instead of the end of the list.
- Choose whether MandoCode connects to Ollama on startup when you also use ACP agents. If an ACP agent is configured, it asks once; with **When needed**, the prompt is available at once and Ollama is contacted or started only for your first native request. Change it in `/config` or with `/config set ollamaStartup always|when-needed|ask`.
- Scroll the conversation one line with Up/Down at the edge of the prompt, half a page with Page Up/Down, or use the mouse wheel over the chat or prompt. Ctrl+Home jumps to the beginning and Ctrl+End resumes following new output. Your draft stays in place.
- Play bundled and personal MP3s with `/music` on Linux and macOS using the same controls as Windows. Linux requires GStreamer 1.0 with playback, MP3 decoding, and audio output plugins. The player no longer depends on NAudio.
- Get a terminal notification when an approval or a proposed plan is waiting, or when a response that took over 30 seconds finishes. WezTerm, iTerm2, Ghostty and kitty show `OSC 9` notifications; other terminals ring the bell. Turn it off with `/config set notifications false`.
- Recall earlier prompts and slash commands with Alt+Up and Alt+Down. Moving past the newest entry restores your draft. Each agent keeps its own history, and `/clear` resets it.

## [0.17.0] - 2026-12-10

> **⚠️ Requires .NET 10.** MandoCode 0.17.0 ships only `net10.0` assets. .NET 8 reached end of support on November 10, 2026. Install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) **before** running `dotnet tool update -g MandoCode`, and run `mandocode --doctor` to confirm your runtime. Previously published versions are unchanged.

**Released on MandoCode's first anniversary: run Claude Code, Codex, and local Ollama agents side by side.** MandoCode is now an Agent Client Protocol (ACP) client, so external coding agents can work in MandoCode panes next to native Ollama agents, collaborate with them, share skills, and carry conversation context between them. Ask open agents questions, delegate work, and follow their replies through compact exchange sections. Use the same snapshot picker in ACP and native panes; ACP snapshots use the connected ACP agent and its current model. Carry an optional source-generated recap when switching agents, and use `/acp-agent` alongside the compatible `/agent-acp` commands. This release also includes clearer ACP session controls, smoother workspace switching, RazorConsole 0.7.0's upstream focus fix, and MandoCode's startup rendering safeguard.

**Special thanks**

A huge thank you to **[@TeseySTD](https://github.com/TeseySTD)**, who contributed the original ACP client in [#140](https://github.com/DevMando/MandoCode/pull/140). That work is the foundation of every ACP feature in this release: the protocol library, the external agent panes, permission relays, and file system support. Thank you for the time, care, and code you've given MandoCode. 🙏

**Highlights**

- **Requires .NET 10.** The .NET 8 build has been removed; see the note above.
- Run external agents such as Claude Code (through an ACP adapter) and Codex in MandoCode panes over the Agent Client Protocol, contributed by [@TeseySTD](https://github.com/TeseySTD).
- Start each interactive launch with a skippable hyperspace animation that resolves into the MandoCode logo.
- Choose an earlier ACP conversation with `--resume`, or continue a specific session id, and restore its recent messages and completed activity when the adapter supports history loading.
- Run ACP builds, tests, and scripts through MandoCode-managed terminals, with live output and lifecycle cleanup via ACP v1 or the built-in MCP bridge.
- Collaborate between ACP and native Ollama agents with agent mentions, questions, background tasks, messages, and progress tracking.
- Discover enabled user/project skills and read their instructions and referenced text files from ACP through the built-in MandoCode MCP bridge.
- Create/import snapshots with Alt+C or `/context-snapshot`, and optionally carry a recap generated by the source agent when switching agent types.
- Read agent exchanges with one participant heading, Request/Reply sections, and status updates that do not add repeated acceptance or delivery notices.
- Run Codex through the existing ACP client, with documented setup and authentication handled by Codex.
- Choose the external agent's permission and behavior mode without starting another conversation.
- Follow ACP tool calls through compact, expandable rows that update in place.
- Switch agents and workspaces with fewer unnecessary redraws and completed terminal frames delivered together.
- Upgrade the terminal UI framework while preserving the startup rendering fix.
- Keep transcript formatting, hyperlinks, and emoji shortcuts compatible with the updated rendering dependencies.
- Clear the clipboard attachment message reliably after sending a prompt.

### Added

- Add a contained RazorConsole hyperspace startup intro that plays once per application launch, animates for about five seconds, holds the finished logo without a version label for two more seconds, and skips on any key. Render frames through the existing widget pipeline without terminal-control writes or transcript entries, stop updates on disposal, and share the banner artwork with the normal startup screen. Redirected or minimal-terminal launches skip the intro; diagnostic/configuration and ACP bridge entry points remain outside the interactive startup flow.

- Add a folder-scoped ACP session picker before switching agents, with direct session IDs and `--new-panel` support. Show choices in a dedicated panel with readable titles, local update times, keyboard paging, and clear continue/cancel controls at the lower right. Hide workspace/agent chrome while the picker is open and restore it without remounting the conversation; keep full IDs in the plain session list. Keep the current pane on cancellation, follow bounded session-list pagination, and fall back to the last remembered session for agents without listing support. Prefer history loading over resume, restore bounded messages, completed tool calls and plans, suppress replay-time permission prompts, and queue new input until loading finishes.

- Run non-interactive commands in host-managed ACP terminals through the five ACP v1 `terminal/*` methods or the built-in MCP terminal tools. Stream bounded stdout/stderr into persistent command rows, report exit status, preserve displayed output after release, and isolate IDs by session. Cancel command trees on Escape and clean up on session clear, crash, restart, folder change, and closure. Apply configured ACP environment rules, validate working directories, and cap command duration, output, and terminal counts. Disable both routes per agent with `clientTerminals: false`; the reusable process backend does not require ACP v2.

- Offer a source-agent recap when switching between native and ACP agents, with opt-out and cancellation before changing runtimes.

- Share enabled user/project skills through read-only MCP discovery, instruction loading, and bounded text-resource reads inside the skill folder.

- Accept `/acp-agent` and `/acp-agent-mode` command spellings alongside the compatible `/agent-acp` commands, preserving argument casing and exposing the new spellings in command suggestions.

- Enable the shared snapshot picker, Alt+C, and snapshot creation/import commands in ACP panes. Add `/context-snapshot` as a picker shortcut. Capture the visible ACP transcript, summarize with that ACP agent and its current model, and attach imported recaps to the next ACP prompt as text. Preserve imports on cancellation or project-update failure, consume successful imports once, and discard them on `/clear`.

- Simplify agent exchanges with one participant heading, compact Request/Reply sections, and status updates in place. Remove repeated request boxes, acceptance notices, and delivery confirmations; keep failures, queued-message notices, and background job references visible.

- Connect ACP panes to MandoCode's open-agent directory, collaboration tools, and saved snapshots through a private built-in MCP server. Use agent mentions and exchange questions or tasks with native and ACP peers while preserving per-agent identity, call-loop protection, cancellation, and job ownership. Restarting or changing folders revokes the old bridge. Disable it per agent with `mandoCodeMcp: false`; native skill management, saved native history, and third-party MCP settings remain separate. ACP recipients decline read-only reviews because their editing permissions cannot be enforced by MandoCode.

- ACP folder changes retain the selected pane's transcript and attempt to continue its session in the new folder. If the adapter starts fresh, offer a bounded recent-text handoff or a fresh context. Send a project-change note before the next request so the agent rechecks old paths and files. Other ACP panes remain unchanged; `/clear` discards pending handoff context. Use the same concise folder-change wording as native conversations, without repeating the connection card or internal acknowledgment.

- Paste clipboard images into ACP prompts with Alt+V when the connected agent advertises image support. Send in-memory PNG image blocks with text, retain per-pane attachment references and size limits, and explain unsupported agents or expired images without sending an incomplete prompt.

- ACP agent-provided commands appear in slash-command suggestions with the connected agent’s display name (for example `[Codex]`), descriptions, and input hints. Advertised commands and arguments are forwarded to the current agent as prompts; session updates replace the list, and MandoCode commands retain precedence on name collisions.

- `/agent-acp-mode` opens a picker for the connected agent's permission and behavior modes, including the current selection and agent-provided descriptions. Select a mode directly with `/agent-acp-mode <name>`. Changes preserve the current conversation, apply only to the ACP session, and are refused during active work. Agents without advertised modes receive an explanation.
- Codex ACP setup guidance through `/agent-acp add codex`, using the pinned `@agentclientprotocol/codex-acp` 2.6.0 adapter and the existing ACP pane implementation. Document installation, external authentication, command boundaries, and the verified connection and streamed reply on Windows. Setup guidance does not install software or change configuration automatically.
- External agents over the Agent Client Protocol (ACP v1, stdio), phases 1–2 of the ACP client. `/agent-acp <name>` switches the current pane to an agent (for example Claude Code through an ACP adapter; `--new-panel` opens a new pane, `stop` returns to the native agent, and the native session stays alive underneath; a source-generated recap can be carried explicitly); `/agent-acp list|status|restart|add|test|remove|enable|disable` manage the `acpAgents` entries of `~/.mandocode/config.json`, and `mandocode --acp-probe <name>` checks a connection. The protocol layer is the new `MandoCode.Acp` library (own thin implementation, no third-party ACP package).
- Agents are started without a shell from a real executable (`.exe`/ELF; `.cmd`, `npx` and shells are refused), after confirming the full command; the confirmation is remembered per command hash and asked again when the entry changes. `acpAgents` is read only from the user config, and `ANTHROPIC_API_KEY` is not passed to the agent by default.
- The ACP pane streams the reply, shows tool calls, plans and diffs, and relays the agent's permission questions as a menu (Escape cancels). It serves `fs/read_text_file` and `fs/write_text_file` inside the project folder, refusing symlinks and junctions that lead outside it, with atomic writes. Escape cancels a turn; an agent that ignores the cancel is shut down with its whole process tree.
- ACP panes keep native-only model settings, planning, saved native history, and integration management separate (`/mcp`, `/skills`, `/history`, `/plan*`, and Alt+S/K/M/H). The snapshot picker and Alt+C work in ACP panes; Alt+V follows the connected agent's image capability. The `@` picker includes agents when the built-in bridge is enabled, while file mentions retain the project-folder guard. `/clear` starts a new ACP conversation, `/copy` and `/copy-code` use that pane's last reply, `/model` selects an advertised model, and `/compact` sends the agent's own command. Folder changes restart only the selected ACP pane and retain its transcript.
- `/agent-acp <name> --resume` continues the last session of the folder (`session/resume`, or `session/load` with the history replayed) and `/agent-acp sessions` lists the agent's sessions; MandoCode remembers only session ids in `~/.mandocode/acp-sessions.json`.
- Optional message trace for debugging an agent (`"trace": true` on the entry or `MANDOCODE_ACP_TRACE=1`): direction, method, id and size per message, never content.
- `ApprovalSelectCoordinator.Cancel()` and an opt-in Escape for approval menus (native menus are unchanged).

### Changed

- Move the Buy Me a Coffee badge alongside the project badges, remove the Made with <3 by Mando badge, and retain a concise support link in the README footer.

- **This release requires .NET 10.** Remove the .NET 8 CLI and ACP library builds, test target, and CI jobs following Microsoft's November 10, 2026 end of support. The NuGet tool package now includes only `net10.0` assets. Install the .NET 10 SDK before updating; previously published versions are unchanged. Update development, test, and release guidance to match.

- Show the startup logo, version, and full command table only in the first agent pane. Additional agent panes retain the startup status and show a single `/help` hint. Display vision support with 😎 and place "MandoCode is ready!" last, immediately after the vision status when supported.
- Show ACP tool calls as persistent, expandable activity rows with status updates in place, concise summaries, and bounded command/output details. Attach completed diffs to their call and show terminal-output limitations only inside the details. Preserve permission denial and mark unfinished calls honestly when a turn ends or is interrupted. Native tool groups retain their existing behavior.
- Present successful ACP connections in a compact card with the agent's display name, selected model, current mode and its advertised description, session origin, and commands to change mode or return to the native conversation.
- Simplify ACP pane headers to the agent's human-readable title, selected model when advertised, and an ACP indicator. Keep adapter versions in diagnostics, and leave the project folder and approval mode out of the header to match native pane presentation.
- Upgrade RazorConsole.Core from 0.6.0 to 0.7.0. Retain `DeferredFocus` for startup and panels so focus requests made from `OnAfterRenderAsync` continue to wait until their render batch completes.
- Adapt transcript rendering, saved-agent history, HTML exports, and emoji expansion to the updated Spectre.Console APIs. Hyperlinks now use the separate link API, and styles use the new value type.
- Update Markdig to 1.5.1 and Microsoft.Extensions.FileSystemGlobbing to 10.0.14 to satisfy the new dependency requirements.

### Fixed

- Keep ACP/MCP pipe acceptance and authentication independent of the creating synchronization context so a busy UI or test context cannot stall the handshake. Allow a bounded 30-second authentication window and report the failing proxy stage and exception type without exposing credentials or pipe names.
- Retain ACP session updates that arrive before session creation or resume has finished registering the session ID. This prevents intermittent missing advertised commands at startup without increasing timeouts; updates for genuinely unknown sessions still receive diagnostics.

- Batch synchronized terminal frames into one output write, reducing fragmented row-by-row delivery during large workspace transitions. Preserve terminal size and encoding, pass non-frame output through, bound buffering, and release interrupted frames at shutdown.
- Enable synchronized terminal frames to reduce visible top-to-bottom repainting on terminals supporting synchronized output. Publish one completed workspace-switch notification instead of three intermediate redraw requests, preserving pane focus and background sessions.
- Reuse unchanged conversation snapshots and transcript groups during focus, scrolling, and status updates. Avoid copying and regrouping the full history on these refreshes while keeping streamed output, tool expansion, late agent replies, and cleared conversations current.
- Reduce unnecessary multi-agent redraws: selecting an agent no longer re-focuses the previous pane when the workspace picker is already closed. Poll top-level status only when visible indicators or tips change, let the root forward workspace and resize updates once, and avoid rebuilding pane content for unchanged Git status. Preserve background streaming, focus safeguards, and inactive-pane dimming.
- Refresh the prompt after submission so the clipboard attachment message clears reliably.

### Test coverage

- Add hyperspace startup regressions covering once-per-host startup, automatic completion, keypress skip, frame cleanup on disposal, clipped frames in small bounds, a shared final logo, and production rendering before any agent pane exists. Verify the finished animation has no version label at regular and compact sizes. The full .NET 10 Release suite passes 2,088 tests with one existing symlink test skipped.

- The ACP session picker/history update passed 2,069 tests with one existing skip on .NET 10 Release. Coverage includes read-only discovery against the mock adapter, folder filtering and duplicate IDs, picker cancellation for current/new panes, direct IDs without local persistence, history-load preference and resume-only fallback, bounded text/tool/plan replay, repeated pagination cursors, suppression of replay permissions, reused tool IDs across turns, queued input delivered once after history, local date conversion, panel placement, hidden IDs, and keyboard selection/paging at narrow sizes. A further 71 focused workspace and layout checks passed after the fullscreen refinement, including real terminal footer placement and chrome restoration without disposing the conversation.

- The ACP terminal update passed 2,038 tests with one existing skip on .NET 10 Release. Coverage includes all five ACP terminal methods, real MCP terminal calls, capability opt-out, active-session validation, literal arguments/environment, stdout/stderr and non-newline streaming, bounded UTF-8 tail output under a large flood, exit status, cancellation with child processes, per-pane isolation, and cleanup on clear, crash, and disposal. Terminal DTOs are checked against the vendored official v1 schema.

- The final ACP collaboration update passed 1,990 tests with one existing skip on .NET 10 Release. Real stdio MCP checks cover tool discovery, owning-pane identity, active-turn restrictions, call-loop prevention, cancellation, snapshot operations, skill precedence/disabled files, resource boundaries, and connection revocation. Component checks cover snapshots without Ollama, import retries and images, optional source-agent handoffs, compatible command spellings, and compact exchange rendering. A regression deliberately announces a command before the session/new response. Final focused checks and user testing also passed.

- Verify frame batching through the actual RazorConsole live canvas: a large-to-blank transition produces identical ANSI output in one underlying writer call. Cover fragmented frame markers, interrupted-frame shutdown, bounded buffering, and output restoration. All 59 selected rendering, workspace, and routing checks pass on both net8.0 and net10.0.
- Cover reuse of long conversation snapshots, updated streaming status, cleared history, retained expansion, and late agent replies. During this rendering work, a full-suite run passed 1,924 tests with one skip on net10.0; net8.0 passed 1,923 with one skip and hit the previously observed ACP command-notification timeout. The final frame-batching change was validated with the targeted checks above. The user also confirmed that batching resolved the visible workspace repaint sweep in their terminal.
- Add rendering regressions for no-op picker closure, one focus transition per agent-tab selection, quiet idle polling, one body repaint per pane on focus changes, and continued awaiting-input updates. A two-pane test that previously rebuilt agent bodies six extra times over 750 ms now performs no extra idle rebuilds.
- Explicitly enable hyperlink support in Markdown rendering tests so their clickable-link assertions run consistently in local terminals and CI.
- Add a component check that focusing and redrawing the prompt repeatedly leaves one prompt in the render tree and keeps keyboard focus on it.
- The RazorConsole upgrade passed its then-current suite of 1,248 tests on net10.0 and net8.0, plus startup, typing, resizing, and CLI packaging checks.
- Add coverage for ACP mode selection, sparse and interleaved tool updates, permission decisions, cancellation and interruption, reused call ids, bounded output, attached diffs, and expansion that stays open during updates. The 95 targeted activity, permission, transcript, and export checks pass.
- The earlier Codex ACP full-suite validation passed on net10.0 and net8.0: 1,919 tests passed and one existing symlink-creation test skipped on each framework. Verify Codex adapter initialization, session creation, a streamed reply, and a session-scoped mode change on Windows.

## [0.16.2] - 2026-11-11

**The startup screen no longer fills with repeated prompt borders.** On some launches the first agent drew its prompt as rows of bottom borders and could not take input; the workaround was to open a second agent and close the first. The 0.16.1 startup change did not address this. RazorConsole remains at 0.6.0. A screenshot of the failure is in [#138](https://github.com/DevMando/MandoCode/pull/138).

**Highlights**

- Fix the corrupted startup prompt that left the first agent unusable.
- Focus requests raised while a component finishes rendering now run after the render batch completes.

### Fixed

- Stop the prompt, and any panel that takes focus as it opens, from being inserted into the interface twice. A focus request made from `OnAfterRenderAsync` dispatched its focus events inside the render batch still in progress, and RazorConsole 0.6.0 then applied that batch a second time. Whether this happened depended on thread timing, so it appeared on some launches and not others. These requests now go through `DeferredFocus`, which waits for the batch to finish. Focus changes from key and click handlers are unchanged. RazorConsole 0.7.0 corrects the dispatch itself; this release does not upgrade to it.

### Changed

- Group CLI components into feature folders for shell, workspaces, conversations, input, project browsing, sessions, settings, onboarding, and activity. Keep component namespaces and behavior unchanged, and document where new components belong.

### Test coverage

- The full suite passes on net10.0 and net8.0 (1,247 tests each). No automated regression covers this failure: it was reproduced, and the fix confirmed, by launching the built CLI in a pseudo-terminal with the timing forced.

## [0.16.1] - 2026-10-21

**Startup and component stability.** The chat prompt now waits for model validation and MCP initialization to finish. Prompt state changes run together on the UI dispatcher, and agents closed during startup cannot start an input loop afterward. RazorConsole remains at 0.6.0.

### Changed

- Improve readability of integration menu navigation, delegation completion, component wiring, and Razor parameter lists; retain intent-focused comments and update outdated engine explanations.

- Add targeted mutation probes, repeated component checks, and a Windows/Linux test workflow for both supported .NET targets; document a terminal smoke checklist.

- Organize tests by unit, component, integration, and compatibility tiers; add a shared widget renderer harness and replace fixed waits in explorer and refresh-feedback tests.
- Strengthen workflow edge and registered-tool assertions, consolidate duplicate graph checks, and replace platform tests that could pass without asserting behavior.

- Separate CLI command handling, planning, attachments, integrations, request processing, lifecycle, and terminal effects into focused component code files.
- Centralize panel visibility and global agent shortcut routing; retain independent agent execution and nested menu state.
- Extract Ollama model inspection, pending image delivery, history serialization, and response-limit notices from the shared AI service.
- Separate component activity updates from direct terminal spinner rendering while preserving the public engine API used by Desktop.

### Fixed

- Keep the chat input loop closed until model validation and MCP startup finish, even when connection-status updates trigger another render. Apply prompt state changes on the renderer dispatcher and avoid starting input after an agent closes during the startup delay.

- Make clipboard-reader overrides work across platforms while retaining native terminal paste on Linux when only the Windows clipboard reader is available.
- Isolate clipboard-command test output from process stdout and verify scoped terminal-control sinks across concurrent agents.
- Stabilize CI layout checks under forced ANSI output, use native paths in checkpoint tests, and restore the process working directory after testing bare `cd` commands.

- Complete pending menu/input requests when an agent closes, including model selection, directory selection, and plan approvals.
- Release callbacks only when the disposing component still owns them, preventing an old component from clearing callbacks registered by its replacement.
- Record diagnostic warnings for failed history serialization and context recap persistence.

## [0.16.0] - 2026-10-06

**A new way to work with agents in the terminal.** Built on RazorConsole 0.6.0, this release introduces multiple workspaces, independent agents, agent collaboration, portable context snapshots, and saved-agent history. A rebuilt interface keeps your conversation readable and your prompt within reach.

### Built with RazorConsole 0.6.0

RazorConsole 0.6.0's **WidgetLayout rendering pipeline** made this release possible. MandoCode's major interface regions now participate in one VDOM-driven layout: workspaces and agent panes, the scrolling conversation, transient progress and previews, the prompt, and interactive menus. Nested Razor components and Flex/Box layout widgets give each region a defined place while component state drives its updates.

Previously, mixing direct terminal output, Spectre.Console prompts, and component rendering required careful coordination of cursor positions, redraws, output order, and keyboard focus. Bringing those flows into a shared component layout reduced that coordination burden and provided the foundation for persistent input, collapsible activity, independent agent panes, and richer menus. Spectre.Console remains part of the rendering stack; the improvement is how its output is composed and coordinated.

**Developer perspective:** With a background in Blazor Server web development, working through nested Razor components, parameters, events, and state updates felt familiar. RazorConsole's layout approach let me bring that experience to the terminal and build a much richer developer workflow for MandoCode v0.16.0. Terminal-specific concerns—display-cell widths, resizing, scrolling, focus, and component identity—still needed deliberate handling, but the component model made the interface easier to organize and extend.

Thank you to the RazorConsole team!

### Added

- **Multiple agents and workspaces.** Open up to four independent agents per workspace, each with its own model, conversation, settings, token statistics, plan, and approvals. Create named workspaces for additional projects or tasks; agents keep working when you switch away.
- **Agent navigation and identity.** Create, focus, close, and rename agents with `/agent-new`, `/agent-focus`, `/agent-close`, and `/agent-rename`. New agents use unique callsigns, with numbered names available as a preference. Alt+N opens an agent and Alt+Left/Right switches agents. Workspace commands and Alt+Shift shortcuts provide similar navigation between workspaces.
- **Agents that collaborate.** Type `@`, then press Tab to switch between Files and Agents. Ask another agent for findings, inspect its status or conversation, request a review, or delegate independent work. Expand agent exchanges to follow requests, messages, tool activity, and replies with live status and timestamps. Background tasks can report progress and completion while you continue chatting; reviews use read-only tools and cross-agent call loops are blocked.
- **Portable context snapshots.** `/context-snap-create` saves a conversation summary without changing the active agent's context or running tools. `/context-snap-import` lets you search, preview, and import one or more summaries into another agent for its next request. Snapshots persist across restarts and work across CLI agents and workspaces. Alt+C opens the browser; snapshot generation supports cancellation and background agent switching.
- **Saved-agent history.** `/history` (Alt+H) searches and previews closed agents by name, project, model, or conversation text. Restore an agent's name, model settings, transcript, token totals, and conversation context. History retains up to 60 closed conversations, confirms deletion, and prevents the same archive from being opened in two CLI windows.
- **Per-agent settings and model selection.** `/agent-settings` (Alt+S) opens Model, Behavior, and Integrations tabs. Save settings for one agent or promote them to defaults for new agents. Switch local or cloud Ollama models through a searchable picker; choose whether a model becomes the default without changing other open agents.
- **File Explorer and project directories.** `/agent-file-explorer` (Alt+E) browses folders and inserts `@` file references at the prompt cursor without losing your draft. Shift+Enter opens an item in its system application. `/change-directory` (Alt+D) changes only the selected agent's project directory while preserving its conversation.
- **Git review.** `/git-changes` (Alt+G) shows staged and unstaged files with color-coded diffs and line numbers. Agent headers display the branch, ahead/behind counts, and clean, modified, or conflict status. Discarding changes requires confirmation; renamed and newly staged files must be reverted through Git.
- **MCP and Skills managers.** `/mcp` (Alt+M) adds or edits stdio/HTTP servers, tests connections, inspects tools, and enables or disables integrations. `/skills` (Alt+K) installs skills from Git, ZIP files, or folders, and supports manual editing, AI-generated drafts, and refinement before saving. User integrations are shared; project skills retain precedence and each agent keeps its own integration settings.
- **Vision attachments.** Referenced PNG, JPEG, GIF, and WebP images reach vision-capable models as image data. On Windows, Alt+V attaches a clipboard image; Ctrl+V also handles images when forwarded by the terminal. Attachment feedback explains unsupported formats, model capabilities, and the 4 MiB size limit. Clipboard images remain in agent-local memory, retaining the most recent eight.
- **HTML transcript export.** `/transcript-save` exports prompts, formatted replies, code, and complete tool/agent output to a standalone HTML file. Use the generated filename or an optional quoted path. Startup and transient progress are excluded, and existing files are never overwritten.
- **Guided setup and model downloads.** First-run setup connects to Ollama, helps choose or download a model, and verifies a real response before saving defaults. `/ollama-pull` browses the live model library with search, sorting, hosting/capability information, tag sizes, progress, and cancellation. Downloads use the configured Ollama endpoint; `/model` switches to the downloaded model.
- **Connection recovery and in-app updates.** `/retry` and `/ollama-serve` can start a missing local Ollama server and reconnect without replaying failed requests. `/update` checks for a stable release and updates global .NET tool installations after confirmation and exit; busy agents or failed history saves prevent shutdown. Source builds and local tools receive manual guidance.
- **Emoji input and keyboard reference.** Type `:` to search emoji shortcodes or use the emoji button. `/keybindings` groups shortcuts by task. Saved `/tips-on` and `/tips-off` preferences control help hints.
- **Spinner Easter eggs.** `BigMiao...` and `Rout...` join the randomly selected loading messages in recognition of RazorConsole's creators and maintainers.

### Changed

- **Rebuilt terminal layout.** Upgrade RazorConsole.Core from 0.5.0 to 0.6.0. Nested Razor components render a scrolling conversation above a persistent prompt, with temporary response previews, randomized spinner verbs, and searchable `/` and `@` pickers. Long prompts wrap and grow vertically within the available pane space.
- **Collapsible activity.** Tool output and agent exchanges expand for inspection and collapse into readable summaries. Final replies and approval prompts remain visible, and restored conversations retain their activity groups.
- **Readable Markdown and command previews.** Improve heading spacing, wrapped lists, code highlighting, table styling, and links. PowerShell approvals show a highlighted multiline preview, working directory, and expandable exact invocation; formatting never changes the command executed, and saved transcripts retain the full invocation.
- **Clearer navigation and status.** Workspace and agent bars keep navigation accessible when tabs overflow. Pane layouts adjust as agents open or close, and switching preserves drafts, scroll positions, and pending approvals. Unfocused agents are dimmed by default; `/agent-dim` and its on/off commands save your preference. Response statistics and session/context information use compact, readable rows; cloud models show session totals without a context bar.
- **More responsive file references.** Show current-directory entries immediately, index subfolders in the background, and refresh cached suggestions when files or directories change. Files and Agents have distinct picker titles with gold Tab hints.
- **Explicit CLI planning.** Use `/plan` to generate a structured plan for review. Ordinary prompts run directly rather than automatically entering plan mode. Plan steps support multiline editing, recovery, and the One-shot it option; Desktop planning behavior is unchanged.
- **Snapshot command names.** Use `/context-snap-create` and `/context-snap-import` in place of `/snapshot-context-create` and `/snapshot-context-import`.
- **Cleaner settings and startup.** Settings show unsaved changes, offer Save/Cancel and global-default actions, and preserve drafts while selecting models. Startup emphasizes readiness and essential commands, shows vision support when available, and keeps the project directory visible beneath each agent's prompt.
- **Updated documentation and demos.** Refresh the README for v0.16.0 with feature demos, shortcuts, grouped commands, and a YouTube walkthrough. Remove obsolete pre-migration architecture and component guides while retaining current documentation and release history.

### Fixed

- **Conversation rendering and focus.** Replies stay in order without overwriting the prompt. Model changes, setup, configuration, learning, approval, and plan-recovery menus use focused component controls and return keyboard input to the selected agent.
- **Multiline editing and paste.** Up/Down navigates explicit and wrapped draft lines before scrolling the conversation at the first or last line. Vertical movement preserves the preferred column, selection, and caret visibility. Ctrl+V inserts clipboard text as one operation when forwarded; queued multiline Windows paste is detected to avoid premature submission.
- **Navigation during background work.** Switch agents while a new agent loads or a context snapshot generates. Alt+W reaches the highlighted agent through open menus and can stop active work before closing it, while retaining history-save checks.
- **Closing and restoring agents.** Remaining panes stay visible and resize correctly when another agent closes. History updates across panes and can recover the last saved conversation after an abrupt terminal exit; it excludes agents owned by another running CLI window.
- **Unavailable model recovery.** HTTP 410 Gone identifies a retired or unavailable model and directs users to choose another instead of retrying or suggesting a server restart. Startup can open the model picker automatically for an unavailable cloud model, and replacement selection restores a usable prompt.
- **Explorer and Git keyboard handling.** File browsing, parent-directory navigation, Git lists, diffs, and confirmation controls retain focus in split panes. Escape dismisses File Explorer even when the prompt is focused.
- **Clipboard and theme output.** `/copy` and `/copy-code` reach the terminal again. Terminal colors survive agent closure and reset only when the application exits; captured output cannot replay cursor-control sequences over the conversation.
- **Plan redirection.** New instructions during an approval stop the old plan's remaining steps. Previously completed changes are preserved while the revised plan is prepared for review.
- **Conversation polish.** Improve spacing between successive replies, wrapped text in narrow panes, emoji presentation, help output, and selection feedback in history and model confirmations.

### Technical details

- **One rendering pipeline.** Razor display output joins the conversation state instead of writing directly over the terminal canvas. Conversation content, transient status/previews, input, and completion popups are nested components. Stable component identities and workspace revisions keep incremental rendering correct when panes close or move.
- **Isolated agent state.** Agents retain separate model settings, context, token totals, plans, and approvals. Switching workspaces preserves chat and plan-edit drafts, scroll positions, and approval selection; hidden workspaces do not register active keyboard focus targets. Local Git queries refresh in the background and share results between agents using the same directory.
- **Snapshot generation and import.** Summaries use an isolated, cancellable Ollama conversation with no tools. An empty summary is retried once with a larger output budget. Snapshots are stored in `~/.mandocode/snapshots.json`; imports queue for the receiving agent's next request, combine across selected snapshots, and avoid importing the same snapshot twice. Generation does not replace live conversation context.
- **Agent coordination tools.** `ask_agent_and_wait` expresses a blocking dependency; `ask_agent_async`, inbox messages, scoped handoffs, background reviews, job updates/cancellation, and timed waits support background coordination. Messages and updates queue for the receiving agent's next turn. Jobs have IDs and visible outcomes, and completion reports render final answers rather than accumulated progress narration.
- **Clipboard and image delivery.** Windows clipboard reads use an STA helper. Clipboard PNGs are held in an agent-scoped store and referenced by synthetic filenames; deleting a reference removes it from the pending prompt. Validated image bytes are attached before the first model request through the existing vision capability checks, rather than expanded as binary file text.
- **Input and command fidelity.** Ctrl+V text insertion preserves indentation, blank lines, and trailing newlines. Vertical navigation accounts for wrapped rows and display-cell widths. PowerShell preview formatting is display-only: the original invocation is preserved for execution and full transcript export.
- **Persistence and shared integrations.** Closing an agent finalizes its history even when its component callback is unavailable; abrupt-exit recovery uses the last saved checkpoint. MCP reconnects replace existing tool bindings. Shared integration updates wait for other agents to finish requests and close settings menus. Skill removal moves files into the user skills `.trash` directory, and project skills take precedence over user skills.
- **Recovery boundaries.** Concurrent agents share local Ollama recovery to avoid duplicate server launches. Missing or retired model failures are distinguished from transport/authentication failures; HTTP 410 is not retried. `/update` waits for the parent CLI to exit, logs results, and blocks shutdown for busy agents or failed history saves. Failed model requests are not replayed automatically.
- **Verification.** The CLI improvement changes passed 1,244 tests on both .NET 10 and .NET 8, with a warning-free .NET 10 Release build. Checks include multiline editing and paste, clipboard image delivery, command previews, transcript export, agent navigation, and incremental multi-turn rendering. README local image/documentation links and formatting were also checked.

### Compatibility and limitations

- .NET 10 and .NET 8 builds remain available. Clipboard image capture is Windows-only, and keyboard shortcuts depend on the terminal forwarding them to MandoCode.
- Direct Ctrl+V clipboard insertion is atomic when the shortcut reaches the application. Native queued-paste detection uses input-burst heuristics and can vary by terminal.
- The former music waveform visualizer is suppressed in the component layout. Interactive subprocess input and cursor-driven animations still need further review.
- A snapshot is a conversation summary, not a complete agent restore; use `/history` to restore an agent. Abrupt-exit recovery restores only content already saved to disk.

## [0.15.2] - 2026-09-24

**A quick fix for the `/` command menu.** In 0.15.1, typing `/` could crash MandoCode in a short
terminal window. If you're on 0.15.1, please update.

### Fixed
- **Typing `/` no longer crashes MandoCode in a short terminal window.** The command menu drew
  every command at once, and in a window shorter than the list (about 35 rows, which includes
  Visual Studio's console) that pushed the prompt above the top of the screen and crashed with
  an `ArgumentOutOfRangeException`. The menu, and the `@` file menu, now show only as many rows
  as fit, scroll as you move through them, and show your position, like "(12/31)", when the
  list is clipped.

### Test coverage
778/778 tests passing on both .NET 8 and .NET 10, including new coverage for which menu rows
are shown: clipping to the window, keeping the selection on screen, and the position counter.

## [0.15.1] - 2026-09-24

**The terminal stops going quiet on you.** After 0.15.0, you sent a message and got a spinner
until the whole answer landed at once. Now you watch the reply being written, a meter shows how
much room the conversation has left, and a long diff no longer shoves the approve/deny menu off
your screen. It also fixes a few annoyances, including one that quietly threw away the context
window size you'd chosen every time you switched models.

### Highlights
- **Live reply preview.** Streamed text shows above the spinner, and output splits at tool calls
  so it reads in order.
- **Context meter.** Shows how full the context window is, so you can `/compact` before the model
  starts dropping early messages.
- **Scrollable approval diffs.** Diffs over 30 lines scroll in a box, and the approve/deny menu
  stays on screen.
- **Context window size persists.** A size you set survives `/model` and `/setup`.

### Added
- **Replies read in the order they happened.** When the model says something before it uses a
  tool ("let me check the docs…"), the CLI now prints that as its own block above the tool's line,
  and the answer that follows as a second block. Before, everything waited until the end and came
  out as one merged block. Auto-continued turns also print as each one finishes. Apps built on the
  engine, like MandoCode Desktop, can now show a reply while it's still being written.
- **Watch the reply being written.** While a reply streams, its latest lines show dimmed above the
  spinner, so a long answer no longer looks like a frozen "Thinking…". The finished reply still
  prints as formatted markdown.
- **Long diffs no longer bury the approval menu.** A change over 30 lines now shows in a scrollable
  window above the approve/deny choices (PgUp/PgDn, Home/End to scroll), with a one-line summary
  left in your scrollback. Before, hundreds of diff lines pushed the menu off screen. Short diffs
  print as they always have.
- **A context meter above the prompt.** A bar shows how full the model's context window is, turning
  yellow and then red as it fills, so you can `/compact` before a small model starts forgetting the
  start of the conversation. Cloud models, which manage their own window, show the token count.
- **`/history` to look back.** Browse this session's conversation in a scrollable window and
  filter it as you type.

### Fixed
- **Tokens per second is back, and cut-off replies say so again.** Since streaming became the
  default, the summary after each reply had lost its tok/s figure, and a reply that hit the token
  limit ended without the notice saying it was cut off. Both are restored, and MandoCode Desktop's
  reply summary gets its speed back too.
- **Numbered lists keep each number beside its text.** When a model left blank lines between list
  items, every number sat alone on its own line with the text underneath and an empty line after
  it. Items now render on one line, as intended.
- **Your context window size sticks.** Switching models with `/model` or `/setup` used to reset
  the context window to that model's recommended size, quietly undoing a size you'd picked. Now
  a size you choose stays until you change it, and the CLI says when it kept it. `/config` also
  gained a Context Window step, so you can change the size without remembering the
  `/config set contextLength` command. Choose "Automatic", or run `/config set contextLength auto`,
  to go back to sizing it per model.

### Test coverage
769/769 tests passing on both .NET 8 and .NET 10. New coverage includes the streamed reply split,
the done chunk that carries tok/s and the cut-off notice, the live reply preview, the context
meter, loose list rendering, and a context window size surviving model switches, including in
configs saved before this release.

## [0.15.0] - 2026-09-10

**MandoCode's AI engine now runs on Microsoft Agent Framework.** The chat layer, its tools, and
plan execution have all moved off Semantic Kernel onto Microsoft's agent and workflow runtime — the
largest change to the engine's internals since it was written. Your models, providers, tools,
skills, MCP servers, and approval prompts are unchanged, and nothing about how you use MandoCode
changes.

What the new foundation buys is **plans that survive real work.** Every approved plan now runs as
durable, checkpointed work that can be observed, paused, retried, revised, and resumed after a
restart, and the workflow planner is the standard execution path for all of them. A plan step is
also no longer gated by a second model call judging whether it is done, which halves the model calls
in a plan run. MandoCode also ships .NET 10 and .NET 8 builds in the same package, with nothing for
you to choose or configure.

### Why this matters (plain-language summary)
- **The engine was rebuilt underneath you, and that is meant to be invisible.** Semantic Kernel is
  gone; Microsoft Agent Framework runs the chat layer and plan execution. Same models, same
  providers, same tools, same approval prompts — the migration is what made durable plans possible,
  not something you have to adopt. If nothing below sounds different, MandoCode will simply behave
  as it always has.
- **A plan no longer disappears with the process.** If MandoCode closes after step two, the first
  two steps stay settled and the remaining work can resume instead of starting over. The CLI shows
  the saved plan at startup and supports both Resume and Discard.
- **The user stays in charge when the plan changes.** `/plan <goal>` forces a plan on demand. Before
  execution, steps can be selected and edited in place; later steps are refreshed so a renamed file
  or changed expected value does not leave the rest of the plan stale. If execution disproves the
  plan, MandoCode can propose a revised remainder and waits for approval before using it.
- **Failures are reported honestly.** Retry, skip, revise, and cancel are distinct decisions. A run
  that reaches the end after skipping failed work says so instead of reporting an unqualified
  success.
- **Plan execution is consistent.** Every approved plan uses the same durable workflow, so retry,
  cancellation, progress reporting, and recovery behave the same way regardless of how the plan
  was created.
- **There is nothing for you to do.** Existing installs keep working exactly as they did. If you
  update .NET later, the next `dotnet tool update -g MandoCode` quietly moves you onto the newer
  build. `mandocode --doctor` reports which runtime you're on if you're curious.
- **.NET 8 stops getting security fixes in November 2026.** Rather than cut anyone off on a
  release they didn't expect, MandoCode carries both builds through that window and drops the
  .NET 8 one after it. The README says so now, so the removal is announced well ahead of time.
- **Cost/risk: contained.** The framework and execution changes are substantial, so both target
  frameworks run the same suite, Desktop has its own host-level coverage, and the approval boundary
  remains in front of every revised plan and file change.

### New & changed slash commands
| Command | Status | Description |
|---|---|---|
| `/plan <goal>` | New | Force a plan for a goal, or show an unfinished one. Uses a proposal-only model call with no access to project tools, so it cannot wander off and start working instead. |
| `/plan-resume` | New | Continue an unfinished plan where it left off, without replaying completed steps. |
| `/plan-discard` | New | Forget an unfinished plan. |
| `/compact` | New | Compress the conversation into a recap and keep going. Unlike `/clear`, the thread of the work survives. |
| `/config` | Updated | `planner` and `plannerEngine` are retired — the workflow planner is always on. `strictPlanVerification` is gone with the verifier it controlled. |

MandoCode also notices an unfinished plan at startup and offers Resume or Discard, so recovering
after a crash or a closed terminal does not require remembering a command.

### Fixed
- **Long plans no longer stall when the host stops reading progress.** If the interface exited or
  errored while a plan was running, progress reporting could block and the run would hang with no
  way forward. Blocked work is now released.
- **A failed verification response no longer discards completed implementation work.** A retry
  reuses the evidence already gathered — confirmed still valid by file hash — instead of rerunning
  the implementation and re-reading unchanged files, so a plan makes progress toward finishing
  rather than repeatedly rechecking itself. File-read results also get more room before clipping,
  and checkpoints preserve partial file changes and pending verification.
- **Session token totals now use provider-reported usage only.** The previous display added rough
  character-based estimates for file and tool payloads to prompt counts that already included
  those payloads. Reads, search, and attachments no longer inflate the visible total or trigger
  estimate-only UI updates.
- **Broad project roots can no longer flood a model with a recursive file listing.** Directory
  references such as `@MandoCode/` now tell the agent to keep subsequent reads and listings inside
  that directory, and the listing tool accepts that directory as an explicit scope. Recursive
  listings are capped with a useful follow-up hint, while the middleware truncates any oversized
  tool result before it enters conversation history. This closes the failure mode where one broad
  listing could add hundreds of thousands of tokens and then be repeated by context retries.
- **Browser tab and frame listings are always read live.** The host's newer browser tools — listing
  tabs, listing embedded frames, and opening a tab — were not marked as live tools, so a repeated
  call could be answered from the recent-call cache. Tab and frame identities change as the user
  opens, closes, and navigates tabs, so a cached listing could hand the agent identifiers that no
  longer existed. Those tools also no longer count as having observed a page: they report identity
  and navigation state, not settled page content.

### Changed
- **AI orchestration moved from Semantic Kernel to Microsoft Agent Framework.** The chat layer now
  uses the framework's agent and tool abstractions, and plan execution uses its workflow runtime
  with checkpointed run state. This is the change everything else in this release rests on: durable
  plans, resume-after-restart, and honest progress reporting are all properties of the workflow
  runtime rather than bookkeeping bolted onto the old chat loop. Existing models, tools, and
  approval prompts are unaffected.
- **A step no longer needs a second model call to be judged complete.** Every plan step used to be
  gated by a separate model that decided whether the step was really done. That doubled the model
  calls in a plan run and, in practice, blocked correct work — rejecting a discovery step for
  finding no build system in a genuinely empty folder, for example. A step now completes on the
  executor's own evidence, measured against acceptance criteria the step carries itself, and the
  plan ends with an explicit test-and-repair phase that has to produce real, observable results.
  Plans are faster and cheaper to run, and a plan can no longer finish green on work that was
  never actually exercised.
- **Strict plan verification is gone rather than kept behind a flag.** The old per-step verifier
  survived one release behind an off-by-default `strictPlanVerification` setting. Two execution
  modes meant two sets of failure semantics and two resume paths to keep correct, for a flag nobody
  was expected to turn on — so executor-owned completion is now the only mode and the setting is no
  longer read.
- **Automatic planning now follows task shape instead of message length.** MandoCode plans
  high-confidence work such as three-step checklists, cross-cutting changes, and requests with
  multiple deliverables. Questions, research, explanations, and narrow edits remain direct, and
  the CLI explains why an automatic plan was selected. `/plan <goal>` remains the explicit
  override.
- **The host now starts automatic plans directly.** It no longer hides a planning directive inside
  the user's message and waits for the model to call `propose_plan`. Rejected-plan follow-ups and
  forced skills use transient system-role guidance that cannot be confused with user-authored text
  or leak into later turns.
- **Plan execution is no longer nested inside `propose_plan`.** The model finishes proposing, the
  host presents the plan, and execution begins only after that turn drains. This removes the root
  cause of duplicate work, stale proposal state, and several spinner/cancellation workarounds.
- **Plan review shows the instruction that will actually run.** The CLI step picker uses keyboard
  rows and the same prompt component as chat, prefilled for in-place editing. Editing an earlier
  step regenerates only the dependent suffix and returns the whole plan for review.
- **Progress reports what each step is doing.** Step narration, retry state, completion counts, and
  resumed execution all use the workflow's durable cursor rather than inferred step numbers.
- **Targets .NET 8 and .NET 10.** The published package carries both, and NuGet selects the match
  for your machine at install time. `net10.0` is listed first, so it is the default target for
  Visual Studio F5 and for `dotnet run -f`.
- **The `planner` and `plannerEngine` settings are retired.** The workflow planner is the only
  execution path now, so there is nothing to select. Setting either through `/config` reports that
  plainly rather than accepting a value it would then ignore. Existing config files carrying them
  are not an error; the keys are simply no longer read.
- **The startup banner tells builds apart.** The version under the banner now keeps a prerelease
  tag, so `v0.16.0-rc.1` no longer displays as plain `v0.16.0`. Previously a test build and the
  release it was cut from looked identical, which is exactly when a stale binary is hardest to spot.
- **Dependencies updated to current releases**, including Model Context Protocol 2.2.0 and
  YamlDotNet 18.1.0. NAudio stays on 2.2.1: version 3 raised its floor to .NET 9 and would have
  dropped .NET 8 users.
- **README prerequisites now ask for the .NET 10 SDK**, with a note that the .NET 8 fallback
  exists and when it goes away.
- **Excluded OllamaSharp's source generator from the build.** The generator ships built against
  Roslyn 5.6, which is newer than the compiler in current Visual Studio and .NET SDK releases,
  so loading it failed the build with CS9057 on developer machines while floating CI runners
  stayed green. It only generates code for `[OllamaTool]`-annotated types, which this project
  does not use, so excluding it costs nothing.

### Added
- **Images can be delivered to models that can actually see them.** A host can hand a captured
  image to the assistant, and whether a model accepts image input is now detected rather than
  assumed. A text-only model is told plainly that a picture could not be examined, instead of being
  handed bytes it would silently discard and then answer around. Screenshots taken during a plan are
  delivered to the step that asked for them, rather than arriving with no context attached.
- **Images are counted toward the context estimate.** A picture occupies real space in a model's
  window, and leaving it out of the running total meant the estimate drifted low exactly when it
  mattered. Image evidence gathered for a retry is dropped when it no longer fits, so a retry cannot
  push a conversation over the limit by carrying attachments it can no longer afford.
- **Hosts can supply their own agent tools.** An application embedding MandoCode can register
  functions of its own alongside the built-in ones, so capabilities that only the host can provide —
  its own windows, panes, or other sessions — are available to the model without changing the
  engine. Tool registration survives model switches and settings changes, so a host attaches its
  tools once.
- **Conversations can be compacted on demand, with `/compact`.** A long session can be condensed
  deliberately rather than waiting for the context window to force the issue, keeping the thread of
  the work while recovering the room to continue it. It is the middle option that did not exist
  before: `/clear` wipes context entirely and starts fresh, while `/compact` replaces it with a
  recap and carries on. Your visible transcript is untouched either way.
- **Hosts can watch shell commands run.** A host may attach an optional command output sink and
  receive each `execute_command` as it happens — the command and its working directory when it
  starts, every line of output as it arrives, and the exit code or the reason it was killed. The
  sink is observational only: it cannot change or block a command, exceptions thrown by it are
  swallowed, and nothing about the command's execution or the output the model receives changes
  when one is attached. It deliberately sees output past the 5000-character cap applied to the
  model's copy, since that cap protects model context and a host display has its own scrollback.
  The CLI attaches no sink and behaves exactly as before.
- **Durable workflow planning.** Each plan step moves through a Microsoft Agent Framework workflow
  with checkpointed run state. `/plan`, `/plan-resume`, and `/plan-discard` inspect and control
  unfinished work without replaying completed steps.
- **Deterministic `/plan <goal>`.** The command uses a proposal-only model call with no access to
  normal project tools. Providers that cannot honor forced tool choice fall back to constrained
  JSON and finally to a safe one-step proposal rather than silently ignoring the command.
- **Retry and replan after failure.** A failed step can be retried with revised instructions,
  skipped, used as the starting point for a replacement suffix, or used to cancel the plan.

### Test coverage
733/733 tests passing on both .NET 8 and .NET 10. Coverage includes workflow topology,
checkpoint storage, resume context, retry behavior, plan revision, semantic step outcomes, proposal
handoff, input handling, scoped directory references, bounded tool results, and version labels.
Desktop adds host-level coverage, and the planner was also exercised through real CLI and Desktop
sessions, including forced process termination between steps. New coverage for the command output
sink pins the properties a host display depends on: the full lifecycle is reported, a non-zero exit
reads as a failure rather than a kill, a bare `cd` produces no report at all, output past the
model's truncation cap still reaches the sink, and a sink that throws on every call leaves the
command running and reporting normally.

## [0.14.3] - 2026-07-28

**The context window is now real.** 0.11.0 gave `contextLength` its best available mechanism —
`OLLAMA_CONTEXT_LENGTH` on daemon spawn — and honestly documented the limitation: it only applied
when MandoCode launched the daemon itself. This release removes the limitation. The window now
rides on **every chat request** as `num_ctx`, which outranks the Ollama desktop app's slider, the
env var, and Ollama's ~4k default — so the setting works no matter who started the daemon, applies
from the next message with no restarts, and (in MandoCode.Desktop) can differ per agent tab.
Live testing on small models then drove two calibrations: conversations now compact *before* the
window overflows instead of after, and the window floor moved to 16k because 8k left almost no
room to converse.

### Why this matters (plain-language summary)
- **"The setting worked on my machine but not on theirs."** The context window — how much
  conversation and code the model can see at once — is MandoCode's most important reliability
  setting, and until now it only took effect if MandoCode started the Ollama engine itself.
  Most users run the Ollama desktop app, whose already-running engine ignored the setting
  entirely: they saw the confirmation messages, but were actually running on whatever the
  app's own slider said. This release makes the setting real in **every** setup, applied on
  the user's next message with no restarts of anything.
- **"The model just returned nothing."** When a conversation outgrew the window, Ollama gave
  no error — it silently discarded the oldest content, *including the model's own
  instructions*, producing empty or confused replies that looked like the model breaking.
  MandoCode now measures each outgoing request first and, when it's close to the limit,
  summarizes older history into a recap and says so in the reply — a visible, graceful
  degradation instead of a silent failure.
- **"Small models seemed dumb — they were actually blind."** At the old 8k floor, MandoCode's
  own instructions and tool definitions consumed most of the window before the conversation
  started, leaving roughly 1.5k tokens of working memory. Small local models compensated by
  inventing details. The 16k floor gives them ~6× the usable memory for well under 1 GB of
  extra RAM/VRAM on the models it applies to.
- **Cost/risk: low.** The per-request mechanism is a standard Ollama option and fails open —
  an unparseable request is sent unmodified rather than erroring. Cloud models are untouched
  (their context is managed server-side). Existing users' configs update automatically on
  their next model switch; anyone needing a smaller window on tight hardware can still set
  one explicitly. Full suite green at 505 tests, and the failure scenarios above were
  reproduced live before the fix and confirmed resolved after.

### Fixed
- **`contextLength` now actually reaches the model.** The env-var mechanism was silently a no-op
  for anyone whose daemon was already running — most commonly the Ollama desktop app's tray
  daemon — so the config value, the "context window sized to Nk tokens" message, and the
  per-model auto-sizing were all cosmetic in that setup. A new `NumCtxHttpHandler` stamps
  `options.num_ctx` onto every outgoing `/api/chat` request (re-reading config per request, so
  `/config set contextLength` is live from the next message — its apply scope moved from
  daemon-restart to immediate). Cloud models pass through untouched (context is server-side),
  a malformed request body passes through unmodified rather than failing the call, and the env
  var is still set when MandoCode launches the daemon so non-MandoCode clients get a sane window
  too. The Ollama HttpClient also moved to an infinite timeout: MandoCode's own stall watchdog
  and request ceiling govern model calls, and the default 100s HTTP timeout could undercut them
  on slow local generations.
- **Context-window guidance pointed at the wrong knob.** The in-chat "context window filled"
  notice steered users to restart the daemon via `/setup`, and `/learn`, `--config show`, and
  the README taught that the desktop app's slider "overrides everything" — all true only of the
  old mechanism. Every surface now describes the per-request behavior: raise `contextLength`
  (or `/clear`); no restarts involved.
- **Music actually plays through a playlist now.** Since the feature shipped, a track played
  once and then went silent forever — while the player still reported "playing" and the
  title-bar equalizer kept animating over dead air. Root cause: NAudio's `WaveChannel32`
  defaults to `PadWithZeroes=true`, which never reports end-of-stream — it pads infinite
  silence — so the `LoopStream` wrapper that was supposed to repeat the track never saw the
  end it was waiting for. The volume channel now ends honestly, and when a track finishes the
  player advances to a random next track in the current genre (a genre with a single track
  simply repeats). Deliberate stops and manual skips never trigger an auto-advance, and a
  playback device failure surfaces in `AudioError` instead of silently looking like playback.
  `LoopStream` is no longer used by the player but remains available.

### Changed
- **The context-window floor is now 16k** (default and the auto-sizing tier for local models
  under 7B; 7B+ stays at 32k). Live testing showed 8k is unusable in practice: the system
  prompt and tool definitions consume most of it before the conversation starts, so small
  models lived in a permanent compaction cycle — summarizing cost more room than it freed —
  and filled the gaps by confabulating. Sub-3B models have small KV caches, so 16k costs them
  well under 1 GB. Existing configs keep their stored value until the next local model switch
  auto-sizes it; a smaller window can still be set explicitly.

### Added
- **Pre-flight context compaction.** Local Ollama never rejects an oversized prompt — it
  silently drops the oldest tokens, system prompt first, which surfaced as an empty response
  at the end of a tool-heavy turn, and the existing overflow recovery (built for provider
  *rejections*) could never fire. Before each send on a local model, the engine now estimates
  the outgoing prompt — chat history plus every tool schema riding along, MCP servers
  included — and when it comes within a safety reserve of the window, collapses older history
  into a recap first and says so in the reply. The reserve (a quarter of the window, clamped
  to 1024–4096 tokens) has to cover two things the turn-start estimate cannot see: tool
  results appended mid-turn — observed live, a single web search re-sent the prompt with
  ~1.2k tokens added and killed a turn that had started under the limit — and the output
  tokens thinking models (qwen3, minimax) spend reasoning before any visible text.
- **Optional agent identity in the system prompt.** `MandoCodeConfig.AgentName` (runtime-only,
  never serialized) lets a host name an AI instance: set, the system prompt opens "You are
  {name}, a local AI coding assistant running on MandoCode…" with a clarifying line that
  MandoCode is the app, not the speaker. Null — the CLI, and any host that doesn't set it —
  keeps the classic "You are MandoCode" identity byte-for-byte. Built for MandoCode.Desktop's
  named agent tabs, where "the app" and "the voice in this tab" are different things.

### Test coverage
505/505 passing (was 486). New `NumCtxHttpHandlerTests` (num_ctx injected into `/api/chat`,
existing options preserved, an already-present num_ctx overridden, cloud/zero passes the body
through byte-identical, non-chat endpoints and malformed bodies untouched, path-prefix match) and
`ContextBudgetTests` (reserve boundaries at 4k/8k/16k/32k including a regression case with the
exact numbers from the live mid-turn overflow). Updated `LengthCutoffNoticeTests` (window-filled
advice steers to `contextLength`, never `/setup`), `ConfigKeySetterTests` (contextLength scope is
now Immediate), and `MandoCodeConfigTests` (16k default and tier rows).

## [0.14.0] - 2026-07-22

**MandoCode remembers.** Close the terminal mid-task, come back tomorrow, run `mandocode --continue` —
and the conversation picks up exactly where it left off. The restore is full fidelity: the model
genuinely remembers what it read, said, and did (tool calls included), not a summary of it. This
release also anchors the model to today's date, ending a class of confusion where genuine current
events were dismissed as fiction.

### Why this matters (plain-language summary)
- **"I lost everything when I closed the terminal."** The CLI's biggest day-to-day friction: every
  session started from zero. Now every conversation saves itself automatically at the end of each
  turn — nothing to configure, no save command to remember, and even a crash loses nothing already
  said. `--continue` (or `-c`) brings it back.
- **"The model called real news fake."** Models ship with training data that ends months in the
  past, and nothing told them today's date. Result, observed live: an assistant read genuine search
  results about a recently announced product, decided the dates were "in the future," and concluded
  its own search tool was fabricating content. The system prompt now carries the current date, so
  current events read as current events.
- **Cost/risk: low and additive.** Saving is best-effort and isolated — a failed write or an
  unreadable session file can never break the chat; the worst case is starting fresh. Users who
  never pass `--continue` see no behavior change beyond the dated prompt.

### Added
- **Session resume — `mandocode --continue` / `-c`** — restores the current folder's most recent
  conversation at startup, with a confirmation line showing how many messages came back (or an
  honest "starting fresh" when there's nothing to restore). Sessions save automatically at the end
  of every turn — including cancelled ones — to `~/.mandocode/sessions/<folder>-<hash>.json`, one
  file per project root (path-hashed, so two folders named `api` can't collide). Writes are
  write-then-rename, so a crash mid-save can't tear a previously good session. `/clear` deletes the
  stored session along with the live one — cleared means cleared. The per-project layout
  deliberately leaves room for a future `--resume`-style picker (choosing among several past
  conversations, not just the latest). Flag parsing now distinguishes flags from the project-folder
  argument in **both** places arguments are read (Program.cs and the console app's own re-parse) —
  without that, `mandocode --continue` would have set the project root to a folder named
  `--continue`.
- **Conversation export/import API** — `AIService.ExportHistoryJson()` /
  `TryRestoreHistoryJson()`: full-fidelity serialization of the conversation (everything except the
  system prompt) via Semantic Kernel's own polymorphic content serialization, so assistant turns
  carrying function calls and tool results round-trip intact. This is the mechanism behind
  `--continue`, and it's shared: MandoCode.Desktop uses the same API for its session restore and
  its "keep memory across a model switch" feature — one tested mechanism, two applications.
- **Date grounding in the system prompt** — the prompt now states the current date with explicit
  guidance: results dated up to today are real current events; only dates after today are the
  future. Refreshed on every session build and settings change.
- **`--continue` launch profile** — a second Visual Studio debug profile so the resume path can be
  exercised under the debugger.

### Test coverage
486/486 passing (unchanged — the suite confirms no existing behavior moved). The resume path was
validated live end-to-end rather than unit-mocked: CLI restore across process restarts, and —
through the same API — MandoCode.Desktop's session restore and cross-model memory carry, including
histories containing tool calls moving between different cloud providers. Dedicated unit tests for
`SessionResumeStore` (path hashing, atomic save, delete-on-clear) are a sensible follow-up.

## [0.13.0] - 2026-06-18

This release is about one thing: **long sessions on big work no longer looking broken.** Building real
projects with MandoCode surfaced a chain of failures where a perfectly healthy model — partway through
writing a large file or reasoning hard — would be declared "stalled" and killed, or would thrash on the
same files until it ran out the clock and timed out. The cause was architectural, and so is the cure:
MandoCode now **streams** responses — on by default for every model — resetting the safety timer on every
token instead of flying blind, plus the supporting plumbing to make sure the fix actually reaches people on
older versions.

### Why this matters (plain-language summary)
Every fix here addresses the same impression — *the tool looks like it died in the middle of real work* — which is the single most corrosive thing a coding assistant can do.

- **"It looked like it gave up — but it was still working."** The headline bug. Ask for something big — a full game file, a heavily-reasoned answer — and MandoCode could stop partway through and report that the model *stalled*, when it was actually generating just fine. The reason is structural: model calls weren't streamed, so the safety timer that's supposed to catch a genuinely-hung model got **no signal at all** during generation. It couldn't tell "healthily writing a 400-line file" from "hung," so once a single response took longer than its budget, it was killed — *every time*, with no way for a retry to help. This is the worst possible failure: it hit precisely when the assistant was being most useful (writing a lot of code at once), and re-running couldn't fix it.
- **"It would spin on the same files and never finish."** A second, related failure: a step meant to create a file would instead re-read the *same already-seen files* over and over and never write anything, eventually dying on the per-step time limit. It looked like deep thought; it was a loop.
- **"The fix has to reach you, not just new installs."** A raised default only helps fresh installs unless existing configs are migrated — and nobody on an older version even knows an update exists. Both are now handled, so improvements actually land where they're needed.
- **What you feel: less waiting, not faster generating.** The model takes the same time to produce the same tokens — but the dead-waiting around it, and the stall-and-retry tax, are gone. In practice that reads as *flying*.
- **Cost/risk to ship:** low–moderate, and deliberately bounded. Streaming is on by default for every model, but it's a **one-command retreat** — `/config set streaming cloud` (cloud only) or `off` (the old non-streaming path) — so anyone who hits a rough model is one line from today's behavior. The riskiest assumption (that the model framework invokes tools correctly while streaming) wasn't reasoned about — it was *watched*, live, on three models spanning cloud/local and structured/text-emitting, *before* `all` became the default. The new behavior is covered by the test suite (now 486 green).

### What it feels like in practice
The watchdog heartbeat is the foundation, but the payoff is what it *unlocks* — the rest of the agent's machinery finally gets room to work. Watched on a real task: a full reskin of a ~1,300-line browser game (renaming every entity, recoloring every draw call, rewording on-screen text across HTML/CSS/JS).

- **A big refactor lands in one turn instead of stalling.** The exact shape of work that used to die at the old 180s/420s caps — a long single-file rewrite plus a flurry of follow-up edits — now runs start to finish. The watchdog only fires on a *genuine* gap, so a healthy ten-minute turn is just a healthy ten-minute turn.
- **Progress you can watch.** Each edit appears in the operation log the moment it's applied, with its live timer, instead of arriving in a delayed clump — tool calls now surface incrementally as the response streams in, rather than all at once after it completes. (A direct, free side effect of streaming: the invocation events that drive the UI fire in real time.)
- **Room to recover.** Because a long turn is no longer guillotined mid-flight, the agent's safety nets actually get to fire: the model can run its own pass to catch a slip it introduced (a mistyped identifier, a half-finished rename) and fix it before wrapping, and when a turn crosses the tool-result budget mid-edit, **auto-continuation** (from 0.11) resumes it in a fresh scope instead of leaving the file broken. None of these are new in this release — but the heartbeat is what keeps the turn alive long enough for them to do their job.

### Added
- **Response streaming with a per-token watchdog heartbeat — on by default for all models** — the real cure behind the stall problem. Model calls now stream and are buffered: each chunk resets the stall watchdog by its full budget, so the watchdog can only fire on a *genuine* gap (no token for `ModelResponseTimeoutSeconds`) rather than on a healthy-but-long single generation — the false-positive is eliminated by construction, not by tuning a number. The stream is assembled into a **non-streaming-shaped result and rendered once, at the end**, so there's no partial or garbled output, and every downstream consumer is byte-for-byte unaffected: the text-emitted-tool-call fallback parser still sees a complete response, and token tracking still works because the final Ollama chunk carries the `ChatDoneResponseStream` the eval counts are read from. A new tri-state `responseStreaming` setting controls scope — **`all`** (default), **`cloud`** (only `IsCloudModel`), or **`off`** (kill switch) — stored as a lenient string so a hand-edited/unknown value heals to `all` instead of breaking config load; change it live with `/config set streaming all|cloud|off` (read fresh per call, no restart). The decision to default `all` was **earned by spikes, not assumed**: `glm-5.2:cloud` and `qwen2.5:1.5b` confirmed structured `autoInvoke` fires each tool exactly once under streaming with the filter (and every dedup/budget/approval circuit) intact and buffered text matching non-streamed; `gemma3:1b` confirmed a tool call *emitted as text* survives the stream as **intact, parseable JSON** in the buffer for the fallback parser, with no double-invoke. (Caveats and the bracketed edge are logged in `docs/KNOWN_EDGE_CASES.md`.) The buffering/heartbeat seam is isolated in `StreamBuffering` so it's unit-tested deterministically without a live model.
- **Config schema versioning + one-shot migrations** — `MandoCodeConfig` gains a `ConfigVersion` stamp and a version-gated `Migrate()` that runs on load and persists immediately if it changed anything. The first migration raises the stall-watchdog default for upgrading users still sitting on a previously-shipped value (180 from ≤0.11.0, 420 from 0.12.0) up to the new **680s** — but leaves a deliberately-customized value untouched, and stamps the version either way so it never re-fires. This is the general mechanism that lets *any* default change reach existing users instead of only fresh installs. (An upgrader receives it the moment they install 0.13.0 — the migration ships *in* this release.)
- **"A newer version is available" update check** — MandoCode now checks NuGet for a newer published version and shows a one-line nudge in the ready banner: `✨ MandoCode <new> is available (you have <current>) — update: dotnet tool update -g MandoCode`. Until now an older install had no way to learn an update existed — which is exactly why the cohort that most needed these fixes wasn't getting them. The check is **non-blocking** (fire-and-forget after connect; startup never waits on the network), **throttled** to once per 24h via `~/.mandocode/update-check.json`, **fail-silent** offline, **stable-releases-only**, and **opt-out** via `MANDOCODE_NO_UPDATE_CHECK`. New `UpdateCheckService`.

### Changed
- **Default cloud model bumped to `glm-5.2:cloud`** — the model this release's streaming work was validated on, and a strong current cloud-tier default (free with `ollama signin`, no GPU). Updated everywhere the old `minimax-m2.7:cloud` default was referenced: config default, `CreateDefault`, onboarding, `/learn` content, the system prompt, CLI help, and the README.

### Fixed
- **A large generation is no longer mistaken for a stalled model** — the immediate fix that the streaming work above makes permanent. The per-call "stall watchdog" (`ModelResponseTimeoutSeconds`) was a flat wall-clock cap on a single *non-streaming* model call; with no stream, nothing reset it during generation, so any response that took longer than the cap to produce in one shot was cancelled and mislabeled a stall. Observed live: a Three.js game's `game.js` step was killed repeatedly — first at the old 180s default, then again near 420s. The default is raised to **680s** as a floor (still well under the 900s / 15-minute request ceiling, so the watchdog still fires *before* the ceiling and the two-timer relationship holds). With streaming on — now the default for every model — the heartbeat makes this floor mostly moot; it's the safety net for anyone who sets `streaming` to `cloud`/`off`, or for a model that can't stream.
- **A no-progress read loop can no longer burn a whole step to the request ceiling** — observed live while building the game: a step meant to create `game.js` instead re-read `index.html` and `style.css` (already held in full) a dozen-plus times across the full 15 minutes and never wrote the file, dying on the request-timeout ceiling ("Step execution timed out"). Two holes let it spin. First, the read-dedup circuit keyed on the exact line range, so re-reading the same *unchanged* file in a slightly different slice (1–200, then 1–100, then 1–38…) minted a fresh key each time and never tripped — and because each read pauses the stall watchdog, only the 15-minute ceiling could stop it. Dedup is now **interval-coverage aware**: it tracks the ranges actually *delivered* this scope (parsed from the result's `(lines A-B of T)` header — not the requested args, so a truncated read can't wrongly mark unseen lines as covered) and refuses a re-read whose range is already covered, while still allowing a read of a genuinely new region — preserving the 0.11.0 large-file paging behavior. Second, a new **no-progress circuit** backstops the shapes coverage can't prove redundant (unbounded re-reads of a truncated file, reads of many distinct files, results with no parseable header): after `ReadLoopCircuitThreshold` (20) delivered reads with zero intervening write/edit/delete, further reads are refused and the model is steered to produce output. Both reset on any mutation, and refused reads don't count toward the loop, so the two layers compose cleanly. (Same root cause as the watchdog item — a single oversized, non-streamed step — which is why streaming is the deep cure and these are the guardrails.)
- **The first-run wizard no longer recommends models that don't exist** — `/setup`'s **Local** picker offered `qwen3.5:0.8b/2b/4b/9b` and then ran `ollama pull` on the chosen tag — but those tags aren't on Ollama, so a brand-new user who picked Local hit a failed pull on their very first run. (Shipping since 0.11.0; the in-app `/learn` and the system prompt already used real models, so the wizard was the lone outlier.) The picker, its size guidance, the skip suggestion, and the README now list real, tool-capable models across a hardware spread: `qwen2.5:1.5b` → `qwen3:4b` → `qwen2.5-coder:7b` → `qwen3:8b`.

### Test coverage
486/486 tests passing (was 449). New `StreamBufferingTests`: content concatenated in order, heartbeat fires once per chunk (including empty / tool-round chunks), the final chunk's `InnerContent`/`ModelId` carried onto the result so token tracking survives, empty-stream handling, and cancellation propagation (so a real stall still classifies as `ModelStallException`). New `InvocationScopeTests` for the read-loop fix: interval-coverage dedup (contained slice redundant; extending / new-region reads allowed; an unbounded re-read redundant only once EOF has been seen; merge across adjacent ranges; gap detection; write invalidation; case-insensitive paths) and the no-progress circuit (trips at the threshold, resets on mutation, constant pinned). New `MandoCodeConfigTests`: the 680 default, the `CreateDefault` version stamp, the migration (bumps both old defaults to 680, preserves a customized value while still stamping, idempotent once stamped), and the tri-state `responseStreaming` setting (defaults to `all`; stays `all` when absent from an older config file; parses leniently — case-insensitive, unknown/empty heals to `all` — and `ValidateAndClamp` normalizes the stored token). The streaming path itself was additionally validated against live models via throwaway spikes — `glm-5.2:cloud` and `qwen2.5:1.5b` (structured auto-invoke) and `gemma3:1b` (a text-emitted call surviving the stream intact for the fallback parser) — before defaulting to `all`.

## [0.12.0] - 2026-06-16

Finishes the approval-menu migration started in 0.11.0 and closes several ways a long plan
could freeze, corrupt its own output, or burn a turn's budget on a runaway loop — all found
by dogfooding.

### Why this matters (plain-language summary)
These are reliability fixes for the single most damaging kind of failure a coding assistant can have: **the tool looking broken in the middle of real work.**

- **The freeze was a trust-killer.** A user kicks off a multi-step task, walks through the first couple of steps, and then — with no error, no spinner, nothing on screen — the app appears to hang. There's no way to tell whether it's thinking, stuck, or dead, so the only move is to kill it and start over, losing the in-progress work. Worse, it was **intermittent** (a timing race), so it couldn't be reliably reproduced and read to users as "this thing randomly dies." Failures you can't reproduce erode confidence faster than ones you can. This was also the most likely reason a user would walk away from a session — it hit precisely when the assistant was being most useful (actively writing code), which is the worst possible moment to lose someone.
- **The garbled-output bug undermined credibility.** On large responses, the screen could show a duplicated, scrambled copy of the assistant's output. Nothing was lost or miswritten under the hood, but a tool that *looks* like it's malfunctioning is treated as untrustworthy regardless of whether it actually is — and "is this output even correct?" is a question we never want a user asking.
- **The runaways wasted time and money.** Two separate failures had the assistant spinning instead of progressing: it could fire the *same* web search 40+ times in one task (burning the entire token budget on identical results), and it could pin a CPU core at 100% for 15+ minutes — fan roaring — stuck in a single text-formatting operation with no way to recover. Both look to a user like "it broke," and one of them costs real tokens every time it happens.
- **Net effect:** the assistant now behaves predictably through long, file-writing tasks — the exact workflow it's built for. No mysterious hangs, no corrupted display, no runaway loops, no lost progress. This is table-stakes stability for anyone relying on it for actual development rather than quick one-offs.
- **Cost/risk to ship:** low. Each is a self-contained fix that reuses a pattern already proven elsewhere in the codebase; no new dependencies, no behavior change for users beyond "it stops breaking," and the full test suite stays green. Several were pinned with live process dumps, not guesswork, so we're fixing the actual cause rather than the symptom.

### Fixed
- **The diff / command / delete / MCP approval menus no longer hang a plan mid-run** — these four `DiffApprovalHandler` prompts were the last menus still using Spectre's blocking `SelectionPrompt`, which 0.11.0 flagged as carrying the same latent keyboard-race as the plan-approval prompt. Spectre's `Console.ReadKey` races RazorConsole's framework keyboard pump (`KeyboardEventManager` polls `Console.KeyAvailable` every 50ms and reads unconditionally); when the pump won the race it swallowed the arrow/Enter keys the prompt was waiting for, and the prompt — with the spinner already stopped and the diff panel already on screen — blocked forever, so the turn never returned and the UI looked frozen. It surfaced a few steps into a plan because that's when the model starts writing files and triggering approvals (an intermittent race, hence "it just stops dead all of a sudden"). All four menus now render through the VDOM `ApprovalSelect` component — the same one the plan-approval menu adopted in 0.11.0 — bridged to the awaiting handler by a new `ApprovalSelectCoordinator` (a TCS bridge mirroring `InstructionPromptCoordinator`). The keyboard pump is now the only console reader on the approval path, so the race is gone by construction. Completes the migration promised in 0.11.0; the step-failure prompt is the last remaining Spectre menu and migrates next.
- **A slow markdown render can no longer dump a garbled second copy over the output** — `RenderMarkdownGuarded` built *and* wrote the rendered markdown inside one background task bounded by `Task.Wait(timeout)`, but `Wait` only stops *waiting*, not the *task*. On timeout the foreground printed the raw-text fallback and moved on while the abandoned task kept rendering, then eventually called `AnsiConsole.Write` on a background thread — landing a second, fully-styled copy on top of the fallback and whatever had since scrolled in (the next step's output, a prompt). The build (the expensive, occasionally-pathological Markdig parse + HTML walk + regex linkify) still runs off-thread, but the console write now happens only on the calling thread and only when the build finished within budget; a build that overruns just computes into a local nobody reads and exits silently. As a bonus the write is now serialized with the surrounding imperative step output instead of racing it, and nothing touches the console off-thread anymore (which also removes a latent deadlock surface). A faulted render also no longer leaks the "Rendering…" spinner.
- **Runaway duplicate web searches no longer burn the whole turn** — observed live: building a researched game, the model fired the *same* `search_web` query 40+ times in a single plan step, spending the turn's entire token budget on byte-identical Tavily responses. The existing guards couldn't catch it — the 2s `_recentCalls` time-window misses once a slow cloud model spaces calls further apart, and the tool-result char budget never trips because web snippets are individually small. New duplicate web-call circuit in `FunctionInvocationFilter`, mirroring the read-dedup circuit but stricter: a second `search_web`/`fetch_webpage` with the same normalized query/URL (per chat turn or plan step) is refused *before* it runs and the model is steered to use the results it already has. Unlike reads there is no "modified-since" escape hatch — the result is in history and nothing in-scope changes it. Failed searches stay retryable (only successful calls are recorded), and a genuinely different query, or the same query in a later step, is allowed.
- **The agent no longer hangs trying to start a dev server to "test" its work** — observed live: after building a Three.js game, the model ran `python -m http.server 8000`, then looped through `start`, `&` backgrounding, and `> log` variants. `execute_command` runs every command to completion, so each blocking server sat with no output until the 30s idle-timeout killed it — ~30s of apparent freeze per attempt, repeated. New long-running-server circuit in `FunctionInvocationFilter` recognizes server/watcher commands (`python -m http.server`, `npm run dev`, the bare `yarn dev`/`pnpm dev`/`bun dev` form without `run`, `vite`, `ng serve`, `flask run`, `dotnet watch`, `php -S`, `webpack serve`, `rails server`, …) — even behind a `cd X && ` prefix or a powershell/cmd wrapper — and refuses them instantly with a steer: MandoCode can't keep a process alive across tool calls, so hand the user the exact command and URL to run it themselves. One-shot commands that exit on their own (builds, tests, installs, git, and the deliberately-allowed `dotnet run`) pass through untouched; `vite build` and `npm run build` are distinguished from their dev-server siblings. A matching system-prompt rule steers the model up front, not just at refusal time.
- **Highlighting a command can no longer pin a CPU core and freeze the app forever** — observed live, repeatedly, and pinned with process dumps: a single core stuck at 100% — once for 17 minutes — inside `SyntaxHighlighter.Highlight`, called from `DiffApprovalHandler.HandleCommandApproval`. When the model runs `execute_command`, MandoCode renders a command panel and bash-highlights the command string. The real cause is an **infinite loop**, not slow matching: the tokenizer's catch-all step breaks on any char that *could* start a token (`/`, `#`, `` ` ``, `@`), but in some languages no rule actually consumes it — most importantly `/` in bash, where comments are `#` and `/` is just a path separator. The position never advanced, so the loop spun in place; because each individual regex call returns instantly, no timeout could ever fire. Net effect: **any bash command containing a path could hang the whole app** — spinner gone, one core hot, RAM flat, no recovery (this work runs synchronously after the spinner stops, and the stall watchdog only guards model calls, which had already returned). Distinct from the approval-menu race above — it reproduced with approvals auto-approved and nothing on screen. Fix: a **forward-progress guarantee** — every loop iteration now consumes at least one character, so an infinite loop is structurally impossible. As defense-in-depth against genuine catastrophic backtracking (a separate risk on adversarial input — and the cause of an earlier, distinct freeze on a `node -e "…"` command), every highlighter pattern also carries a 1-second match timeout with a fallback to plain escaped text, and inputs over 20,000 chars skip tokenizing entirely. Hardened more broadly too, since the same render path runs other regexes: a **process-wide regex match-timeout (10s)** now backstops any pattern — ours or a library's — that doesn't set its own, so a runaway match throws instead of pinning a core; and the response-parsing fallback degrades to the model's raw text on timeout rather than surfacing an error or losing the reply. (Remaining belt-and-suspenders for a future release: run all post-response formatting off-thread behind a spinner, like the markdown renderer already does, so even a non-regex slow path can show progress instead of a gap.)

### Test coverage
449/449 tests passing. New: `WebCallDedupCircuitTests` (the 40×-identical pathology runs once, whitespace-normalized duplicate caught, different query and per-step repeat allowed, `fetch_webpage` dedup, failed-search stays retryable); `LooksLikeLongRunningCommand` cases in `FunctionInvocationFilterTests` (servers/watchers blocked including behind `cd &&` and wrappers and the bare `yarn dev`/`pnpm dev` form; builds/tests/installs/`dotnet run`/`vite build` allowed); and `SyntaxHighlighterTests` — normal highlighting intact, oversized input returns escaped plain text, adversarial backtracking inputs complete under the timeout, and forward-progress cases (`/`, `@`, backtick in bash; `@` outside a C# verbatim string) that, before the fix, would spin forever — a regression there hangs the run rather than asserting, which is exactly how the bug first slipped through a disrupted test session. The two console-orchestration fixes (approval-menu migration, markdown render) remain verified by build (warnings-as-errors) and live dogfooding, as their `App.razor`/`DiffApprovalHandler` paths aren't reachable by the unit harness.

## [0.11.0] - 2026-06-11

Agentic-loop hardening and prompt trust: every fix in this release closes a way a long session
could hang, thrash, silently lose its mind, or roll past the user's "stop" — each found by
dogfooding and verified live. Every interactive menu now speaks one visual language, arrow keys
are deterministic, and plan cancellation is enforced by the app instead of requested of the
model. Under the hood, the largest file in the codebase was decomposed and warnings are now
build errors — so this release also makes the next one safer to build. Web search also stops
depending on DuckDuckGo's goodwill: an optional free Tavily key makes it reliable.

### Fixed
- **Models no longer recite their knowledge cutoff instead of using the web search they have** — observed live on minimax-m3: asked for current weather, the model claimed "I don't have any tool to fetch live weather feeds" (false — search_web was registered), recommended the user try Google and weather.com, and asked permission to search instead of searching; the same setup on minimax-m2.7 searched fine. Two causes. First, the prompt's web guidance was a passive "use search_web when you need current information" buried at guideline #9 — no match for a trained cutoff-disclaimer reflex, and once a model disclaims live access once, self-consistency keeps it disclaiming for the rest of the conversation (the bad session opened with a from-memory-answerable question, which set the no-search precedent). Second, the static prompt advertised search even when `EnableWebSearch` was off. `SystemPrompts.MandoCodeAssistant` is now `BuildMandoCodeAssistant(webSearchEnabled)`: enabled, an assertive LIVE WEB ACCESS section instructs search-FIRST for anything recent (no asking permission), forbids claiming a lack of internet access, and forbids punting the user to Google; disabled, the prompt stops advertising tools that aren't registered and points at `/config set websearch true` instead. `AIService` rebuilds the prompt on every settings path, and `RefreshSettingsAsync` swaps the in-history system message in place so toggling websearch mid-conversation actually reaches the model instead of waiting for the next `/clear`.
- **"Cancel the plan" now actually stops the work — immediately** — cancelling at a diff approval previously only set a flag that the plan runner checked *after the whole step finished*. A step that wrote three files kept right on presenting file #2 and file #3 for approval after the user had already cancelled at file #1, because Semantic Kernel's auto-invoke loop was still executing the response's remaining tool calls — and the "stop all further work" message returned to the model is a polite request that models demonstrably ignore (the same lesson as the plan-prompt cancel fix below). New plan-cancellation circuit in `FunctionInvocationFilter`, first in priority above the budget and dedup circuits: once a scope is flagged cancelled, **every** subsequent tool call — writes, reads, commands — is refused mechanically, before any approval UI is reached. Cancellation went from a stop sign the model could roll through to a stop gate. Covered by regression tests reproducing the exact observed 3-file scenario, including that a fresh turn isn't poisoned by a previously cancelled scope.
- **Arrow keys at the plan-approval menu no longer get eaten ("press twice" lag)** — two console readers were racing: Spectre's blocking `SelectionPrompt` and RazorConsole's framework keyboard pump (`KeyboardEventManager` polls `Console.KeyAvailable` every 50ms and reads unconditionally — no focus check, no pause API, and its `IConsoleInput` seam is `internal` so it can't be substituted). An arrow pressed while Spectre was mid-repaint sat in the buffer just long enough for the pump to steal it and drop it (no focused VDOM element exists mid-turn). The plan-approval prompt is now a VDOM component (`ApprovalSelect`) fed by the pump itself — one reader, no race, by construction. The remaining Spectre menus (step-failure prompt, the four `DiffApprovalHandler` approvals) carry the same latent race at lower traffic and migrate next using the same component.
- **Changing settings mid-task can no longer freeze the stall watchdog permanently** — `/config set` rebuilds the kernel; the rebuild detached event handlers from the old `FunctionInvocationFilter` even when a tool call was still in flight on it, so that call's completion never reached the pending-function tracker. The count stayed pinned > 0 and the stall watchdog — which only resumes at count 0 — stayed paused for the rest of the session (the same failure surface as the pending-count leak below, through a different door). `BuildKernel` now deliberately leaves the old filter's handlers attached: in-flight calls complete and decrement correctly, nothing fires twice (new calls route through the new kernel), and the old filter becomes collectible once its calls finish.
- **Step-failure "How would you like to proceed?" prompt no longer fires as a fake-async method** — `HandleProgressEventAsync` was declared `async` with a fully synchronous body (CS1998); now an honest synchronous `HandleProgressEvent`. Surfaced by the new warnings-as-errors policy below.
- **Assorted hardening from a full-codebase review** — `ValidateModelAsync` disposes its HTTP response; `RequestTimeoutMinutes` is clamped by `ValidateAndClamp` like every other numeric setting (a hand-edited `"requestTimeoutMinutes": 999` previously loaded unclamped); `FileSystemPlugin`'s grep/search loops only swallow file-access exceptions (`IOException`/`UnauthorizedAccessException`/`NotSupportedException`) instead of everything; `MusicPlayerService` teardown disposes each NAudio object in its own guarded step so one failing `Dispose` can't skip the rest.

- **Concurrent approval prompts can no longer deadlock the session** — new `ApprovalPromptGate` (a `SemaphoreSlim(1,1)` async mutex) serializes every interactive approval surface: diff, delete, command, MCP, and plan approval. The kernel runs with `AllowConcurrentInvocation = true`, so a model response containing two approval-gated tool calls opened two blocking Spectre prompts at once — both looping on `Console.ReadKey`, stealing each other's keys. The visible prompt completed; the invisible one blocked its function forever, the turn never ended, and the input prompt never returned. This was the primary cause of the "agent suddenly stops and won't display the prompt" hang on long agentic loops. The plan-approval prompt holds the gate only around the prompt itself, never around execution — plan steps' own approvals take the same gate, so holding it across `ExecutePlanAsync` would deadlock the first step.
- **Pending-function-count leak permanently paused the stall watchdog** — `FunctionInvocationFilter.OnFunctionInvocationAsync` incremented the count and fired `OnFunctionStarted` ~250 lines before the `try/finally` that decremented it, with seven hand-rolled cleanup copies on the early-return paths. An exception anywhere in that window (UI event handler, approval callback) skipped the decrement; the filter is long-lived, so `PendingFunctionCount` stayed pinned > 0 for the rest of the session and the stall watchdog — which only resumes at count 0 — never resumed again. Any later genuine model stall then hung silently until the 15-minute request ceiling. Restructured: one `try/finally` owns the lifecycle (`InvokeCoreAsync` split), all seven manual copies deleted. The MCP approval gate also moved inside the lifecycle so the watchdog pauses while the user deliberates at an MCP prompt, like every other approval.
- **Approval awaits now observe cancellation** — all five approval awaits (MCP, edit, write, delete, command) are wrapped in `WaitAsync(context.CancellationToken)`. A wedged prompt previously blocked an await that observed no token, which defeated Esc, the stall watchdog, AND the request ceiling simultaneously — the turn could never unwind.
- **"Cancel request" at the plan-approval prompt actually cancels** — it previously returned a "stop here" string to the model as a tool result, a polite request that a frontier cloud model was observed simply ignoring (it executed the cancelled plan's steps itself via direct tool calls). Now it cancels `_requestCts` — the same mechanical path as Esc — so the turn unwinds regardless of what the model thinks of the instruction.
- **One plan per turn, enforced mechanically** — observed runaway: a model completed a 5-step plan, immediately started building an uninvited duplicate of the project, then proposed a third round of work. `PlanHandoff`'s recursion guard only covers a plan that's still running. New `InvocationScope.PlanAlreadyProcessed` circuit: once a real plan (≥1 step) is handled — executed, rejected, or cancelled — any further `propose_plan` in the same turn is short-circuited with a stop directive. Malformed/empty proposals don't consume the slot, so a legitimate retry with corrected steps still works. The plan-completion summary returned to the model now also ends with an explicit wrap-up directive ("respond with a brief summary; do NOT create more files or propose another plan").
- **Plugin-level `edit_file` failures now count toward the N=3 edit-failure circuit** — the circuit previously only counted preview-level failures. The preview validates `old_text` against a snapshot captured at interception; when an earlier edit in the same concurrent batch landed in between, the plugin's re-validation failed AFTER the preview passed — and those failures bypassed the circuit entirely. Observed live: 9+ consecutive "Could not find the specified text" misses on one path with no trip. `UpdateScopeForCompletedCall` now records error-result `edit_file` calls into the same counter.
- **Per-scope bookkeeping keys are normalized across path aliases** — the model was observed addressing one file as both `Games/index.html` and `src/MandoCode/bin/Debug/net8.0/Games/index.html` (the plugin's `StripRedundantRootPrefix` resolves both to the same file). Edit-failure counts, read-dedup keys, and modified-since-read tracking keyed on the raw strings, so an alias switch split the circuit counters and dodged trip thresholds. The plugin's resolution is now extracted as `FileSystemPlugin.ResolvePath` and the filter normalizes every bookkeeping key through it. Pre-execution content capture (diff previews) uses the same resolution, so aliased edit/write/delete targets now capture the real file instead of silently skipping the preview.
- **`cd X && <command>` no longer swallowed by the cd interceptor** — `execute_command`'s cd handling treated the entire compound string as a directory path and failed with `No such directory: "X" && <command>`. Compound commands (`&&`, `;`, `|`) now fall through to the real shell; bare `cd <dir>` still retargets the project root.
- **`qwen3-coder:480b-cloud` was misclassified as a local model** — every cloud check was `Contains(":cloud")`, but size-variant cloud tags end in `-cloud`, not `:cloud`. Worst impact: `CheckCloudSignInAsync` told users whose only cloud model was qwen3-coder that they weren't signed in. Centralized into `MandoCodeConfig.IsCloudModel` (matches both suffix forms) and adopted at every former call site.
- **A completed plan's work can no longer be bulldozed by the model that requested it** — plan steps execute in isolated chat histories, so the outer model never sees them run; all it got back was "Successfully completed N of N steps," and models routinely treated that verdict as "not started yet." Observed live: after a 4-step plan finished a working 740-line build, the outer model re-created the project folder and replaced the finished file with a fresh 63-line skeleton — every write auto-approved because the user had picked "don't ask again" during the plan, until a server error killed the turn mid-rewrite. Two layers, same doctrine as the cancellation fixes above (a stop gate, not a stop sign). Persuasion: `PlanHandoff` now returns an **evidence manifest** instead of a verdict — per-step statuses with capped result digests (~500 chars each, the whole manifest bounded so it doesn't eat small local context windows), the file operations recorded at the invocation-filter choke point (ground truth that the call ran and succeeded, not a model self-report), and an explicit stop directive. Enforcement: a new **post-plan mutation circuit** in `FunctionInvocationFilter` refuses `write_file`/`edit_file`/`delete_file`/`delete_folder`/`create_folder` for the rest of the turn once a plan has completed ≥1 step. Reads and shell stay allowed so the model can inspect results; rejected plans never arm the gate (the model must stay free to do the work directly); the gate is turn-scoped, so the next user message edits freely. Verified live: the same scenario now ends with a 278-token summary referencing the manifest and zero post-plan tool calls.
- **Plan steps now see the user's actual request, not the model's summary of it** — steps were seeded with only the `propose_plan` goal, a lossy distillation. Observed live: "in @STarfox/ create a starfox64 inspired game…" became goal "create a starfox64 inspired game in three.js" — the folder reference vanished, every step wrote to the project root (editing a leftover `index.html` from an earlier run), and the final summary then claimed the game was "in the STarfox folder." `ChatStreamAsync` now captures the turn's verbatim user message — including the @file/@folder expansions — and every step's context includes it under an "Original Request" header declared authoritative for target folders and paths. Head-capped at 4k chars so a pasted @file can't flood every step's context on small local models (paths and intent lead a prompt, so they always survive truncation). Step-context construction extracted to a static, tested `AIService.BuildStepContext`. Verified live: the next run's first action was `CreateFolder(StarFox)` and every diff landed in `StarFox/`.
- **The `done_reason: "length"` cutoff warning no longer misdiagnoses** — one stop reason has three causes needing different cures, and the old message always said "increase max tokens with /config", which is exactly the wrong knob in two of them. New `BuildLengthCutoffNotice`: output ≈ `maxTokens` → genuine response-cap advice; output far below the cap on a local model → the context window filled (points at the Ollama desktop app's Context length slider — which defaults to ~4k — or the `/setup` daemon restart); same on a cloud model → server-side window, `/clear`/smaller-request advice with no local-daemon nonsense. Empty-content cases note that thinking models (qwen3, minimax) can spend the whole budget on internal reasoning with nothing visible to show.

### Added
- **Tavily web search with DuckDuckGo fallback** — DuckDuckGo's free HTML endpoint rate-limits and temporarily blocks IPs under normal agentic use, so `search_web` could randomly fail with an opaque error. `WebSearchPlugin` now prefers [Tavily](https://www.tavily.com/) (an LLM-optimized search API with a free ~1,000-searches/month tier) whenever a key is configured, keeping DuckDuckGo as the zero-config default and as the fallback when Tavily itself fails. Onboarding is deliberately just-in-time rather than upfront: when DuckDuckGo blocks a search (403/429/503 or its bot-challenge page), the tool result returned to the model explains why, where to get a free key, and the exact `/config set tavilyKey <key>` command — so the assistant teaches the fix in context at the exact moment search fails, which is when the user actually cares. Setting the key fires one live verification probe against Tavily and reports `✓ verified` / `✗ rejected` immediately (the key saves either way — the user may be offline). The key is masked everywhere it's displayed (`tvly-…7890` in `/config show`, `DescribeKeys`, and set confirmations), clearable with `/config set tavilyKey clear`, and overridable via the `TAVILY_API_KEY` environment variable — which deliberately bypasses the Program.cs env-override pattern so a later `Save()` never persists an env-provided secret to disk. The `/setup` wizard gains a skippable step 7 (default: skip) explaining the trade-off, with keep/replace/remove handling for an existing key. New `SetResult.PostSetValidation` delegate lets `ConfigKeySetter` stay synchronous and shared between the CLI and in-app command (below) while both run the async key probe post-save.
- **In-app `/config set <key> <value>`** — change any setting without leaving the session (or losing the conversation). When an error message says "raise the watchdog: /config set modelResponseTimeout 300", the user can now do exactly that, in place. With no arguments it lists every key with its current value and valid range. Backed by a new shared `ConfigKeySetter` used by BOTH the in-app command and the CLI's `--config set`, so key names and validation can never drift apart again — they already had: the stall-watchdog error recommended a `modelResponseTimeout` key the CLI didn't actually have (now it does, with `watchdog` as an alias). Kernel-baked settings (temperature, maxTokens, toolBudget, plugin toggles) apply via a new history-preserving kernel rebuild (`RefreshSettingsAsync`); live-read settings take effect on the next message; restart-scoped keys say so explicitly.
- **Ranged reads: `read_file_contents(relativePath, startLine?, endLine?)`** — the ~10K output cap is unchanged, but truncation now cuts at a line boundary and names the exact resume point: `[truncated at line 312 of 1051 — call read_file_contents with startLine=313 to continue]`. Closes the "editing blind" failure on large generated files: the model could only ever see the first ~third of a 1,000-line file, composed `old_text` from memory of code it wrote below the truncation horizon, and thrash-looped on "Could not find" errors. The read-dedup key includes the range so paging is never mistaken for a redundant re-read; CRLF files round-trip byte-exact so what the model sees is what `edit_file` matches. New `LARGE FILES` system-prompt section teaches the model to page to the section it's editing and never compose `old_text` from memory.
- **`contextLength` config → `OLLAMA_CONTEXT_LENGTH` on daemon spawn** — the SK Ollama connector exposes no `num_ctx`, so MandoCode never set the context window; local models ran at Ollama's ~4k default, silently truncating the system prompt and earlier reads as agentic conversations grew (the root cause behind "model forgot its instructions" and several stall patterns). When MandoCode starts the daemon it now sets `OLLAMA_CONTEXT_LENGTH` from config (default 8192, `0` = leave Ollama alone, clamped 2048–262144, `--config set contextLength <n>`). Only applies when MandoCode launches the daemon — desktop-app users are steered to the app's own Context length slider by the new diagnostics.
- **Hardware-tier context auto-sizing** — picking a local model in `/setup` or `/model` sizes the window from the parameter count in the tag (<3b → 8k, 3–6b → 16k, 7b+ → 32k; unparseable tags → 8k floor): the user self-selected the model knowing their GPU, so the tag is the best hardware signal available without probing VRAM. Cloud picks leave the setting alone (context is managed server-side at the model's full window). `MandoCodeConfig.RecommendedContextLength` is the single mapping.
- **`/learn` teaches the context window** — new section with the "model's desk" analogy, the silent-forgetting failure mode, the ~0.5–1.5 GB VRAM per 8k rule of thumb, a warning that the Ollama desktop app's slider defaults to a small 4k, and an advanced note on `OLLAMA_KV_CACHE_TYPE=q8_0`.

### Changed
- **`/model` is now an actual quick switch** — pick a model, done. The max-tokens picker step is removed from the flow (response length lives in `/config`); local picks auto-size the context window per the tier mapping. The command was also mislabeled everywhere as picking "context size" — `MaxTokens` maps to Ollama's `NumPredict`, the per-reply output cap, not the context window. All labels now say what the knob does.
- **Max-response-tokens tiers trimmed to 2k–64k** — the 128k/200k tiers were context-window numbers wearing the wrong hat; no single reply is 200k tokens, agentic work is chunked across tool calls by design, and on local models a reply can't exceed the context window anyway. `MaxMaxTokens` lowered to 65536; `ValidateAndClamp` heals existing configs saved above it. Picker explainer now states explicitly that this is not the context window.
- **Recover from "request body too large" / HTTP 413 errors** — `RetryPolicy.IsContextOverflowError` now matches `"request body too large"`, `"request entity too large"`, `"payload too large"`, `"413"`, and `HttpRequestException.StatusCode == 413`. Previously these transport-level rejections (Ollama's Go HTTP server enforces a request-body size limit before the model ever sees the prompt) fell through to `FormatHttpFailure`, which printed "Make sure Ollama is running: ollama serve" — wrong advice since the daemon was fine and the payload was too big. Now they route through `CompactChatHistoryAsync` and auto-retry the same way model-side context overflows do, so a long agentic session that blows the HTTP body limit recovers transparently instead of dying with a misleading sign-in nag.
- **Shell-based file reads via `execute_command` are refused** — new circuit in `FunctionInvocationFilter.OnFunctionInvocationAsync` short-circuits commands whose first verb matches `type|cat|head|tail|more|less|nl|gc|Get-Content|findstr|grep|sls|Select-String|sed|awk` and steers the model back to `read_file_contents`. Models that hit `read_file_contents`'s 10K cap on large files were falling back to `type foo.js | more +555` or `findstr /n "x" *.cs`, which bypassed the duplicate-read circuit and dumped fresh file content into chat history on every call — a major contributor to runaway request-body growth. The check uses a word-boundary regex so `typescript`/`category`/etc. don't trigger, and piped filters like `git status | grep modified` still pass through (only the leading verb counts).
- **`edit_file` "Could not find old_text" error includes the current file content** — `BuildEditPreview` in the filter and `EditFile` in the plugin both attach a content hint (capped at 5K chars with a truncation marker) when the match fails. Previously the model's only recovery path was to fire a separate `read_file_contents` trip, which contributed to the cascade of redundant reads in long sessions. With the content inline, the model can correct its `old_text` and retry in the next call without the round trip.
- **Edit-failure content hint is deduped per (scope, path)** — `InvocationScope.HasEmittedEditHint` / `MarkEditHintEmitted` track which paths have already had their content shipped this turn. First failure emits the 5K hint; subsequent failures emit a one-line pointer back ("the content was attached to an earlier failure — re-examine it"). Without this dedup, a model stuck in an exploratory loop (e.g. 20 failed edits on the same file as it hunts for the right region) shipped the same 5K blob 20 times, defeating the cascade-prevention the hint was meant to provide. `RecordWrite` clears the flag because the file's content has changed and any prior hint is stale.
- **N=3 edit-failure circuit per path** — `InvocationScope.RecordEditFailure` / `GetEditFailureCount` track consecutive failed `edit_file` attempts per path. After `InvocationScope.EditFailureCircuitThreshold` (3) failures without an intervening write, the filter refuses further edits on that path and steers the model toward `read_file_contents` (with a targeted line range) or `write_file` (whole-region rewrite). Caps the wasted-call cost of a stuck loop independently of the content-hint dedup — three retries is enough to absorb a normal "fix old_text and try again" pattern, but short enough to short-circuit a thrash loop before it eats the turn.
- **"Cancel the plan" from the step-failure prompt actually cancels the plan** — `TaskPlannerService.ExecutePlanAsync`'s generic exception catch was deciding `shouldCancel` BEFORE the `yield` that prompted the user. So a "Cancel" pick set `plan.Status = Cancelled` after the catch had already committed to "skip and continue", and the loop silently moved to the next step. Decision moved to after the yield; added a `plan.Status == Cancelled` guard at the foreach loop top as defense in depth (the previous version only checked `cancellationToken.IsCancellationRequested`, which the user-prompt path doesn't trigger).
- **`AIService` decomposed (~1,550 → ~1,100 lines)** — the ~450-line text-based function-call fallback (for local models that emit tool calls as JSON text) moved to its own `FallbackFunctionCallExecutor` service, and the duplicated timeout/stall-watchdog/retry/token-recording scaffolding that existed once in the chat-turn path and again in the plan-step path is now a single shared `ExecuteModelCallAsync` with typed cancellation classification (`ModelStallException` / `ModelCallTimeoutException`). The two copies had already started drifting; a watchdog fix now lands once and applies everywhere.
- **Warnings are now build errors** — `TreatWarningsAsErrors` enabled in both projects after fixing all five outstanding nullability warnings properly (`[MemberNotNull]` on `BuildKernel`, no `null!` suppressions). The warning count is locked at zero permanently.
- **Default stall watchdog raised from 180s to 420s** — model calls are non-streaming, so the watchdog receives no signal while the model generates and cannot distinguish "healthily generating a long reply" from "hung." With the response cap now at honest values, long single-round generations are possible — and on a busy cloud provider (~10 tok/s observed), a several-thousand-token reply legitimately runs past 3 minutes. Observed live: a plan step composing a design document was killed mid-generation by the 180s watchdog. 420s keeps genuine-stall detection bounded while giving slow generations room; existing configs keep their saved value (`/config set modelResponseTimeout 420` to adopt). The durable fix — streaming model calls with per-chunk watchdog resets, so the watchdog measures *silence* rather than *duration* — is tracked for a future release.
- **Folder creation reviewed, deliberately left unprompted** — audited whether `create_folder` should gate like writes/deletes. Verdict: it can't overwrite or destroy anything, it's confined to the project root, `write_file` (which is gated) already creates parent directories anyway, and git doesn't track empty dirs — while prompting for it would erode the attention users give to the approvals that matter. Documented decision, zero code.

### UI
- **One palette across every menu in the app** — green = proceed, warm gold = redirect/decline, red = destructive, black-on-deepskyblue1 = current selection, deepskyblue1 = prompt titles. Applied to all five approval prompts (diff, command, delete, MCP, plan), the step-failure prompt (gold Skip / red Cancel the plan), `/config`, all four `/setup` wizard menus, every onboarding menu, `/model`, `/skill`, and the music genre picker. Neutral pickers (models, genres, skills) get the title + highlight only — option colors stay reserved for decision prompts so the green/gold/red semantics keep their meaning. Supersedes 0.10.0's green-highlight convention. Both `App.razor` and `ConfigurationWizard` expose a shared `SelectionHighlight` style so future prompts inherit the standard by reference.
- **New `ApprovalSelect` Razor component** — arrow-key decision menu rendered through the VDOM with per-option colors (something RazorConsole's stock `Select` can't do), the standard highlight treatment, and a `>` indicator matching the Spectre look. Awaits observe the cancellation token, so Esc/timeouts unwind a turn stuck at the prompt. Component docs capture the hard-won rendering rule: element structure must stay identical across renders (vary attributes, never swap element shapes) or RazorConsole's VDOM differ collapses the menu.

### Test coverage
393/393 tests passing. New: `SystemPromptsTests` (LIVE WEB ACCESS section present with anti-disclaimer rules when web search is on, no tool advertising when off, core identity intact in both variants), `tavilyKey` cases in `ConfigKeySetterTests` (set/clear aliases, masking in every message and listing, the wrong-prefix warning, the post-set validation hook), `FallbackFunctionCallExecutorTests` (36 cases — all three text-call JSON formats, escaped-string arguments, nested braces, name/parameter normalization), `PlanCancellationCircuitTests` (the exact observed cancel-leak scenario, driven through a real Kernel), `PostPlanMutationGateTests` (gate refusal without invocation across all five mutating functions, reads still allowed, fresh-scope reset, rejected plans not arming the gate, manifest content and capping, partial-completion arming), and `PlanStepContextTests` (verbatim-request inclusion, head-truncation survival of folder references, last-2 previous-results window).

## [0.10.0] - 2026-04-27

### Fixed
- **Nested same-name folder reads** — `read_file_contents`, `write_file`, and `edit_file` no longer mangle paths when a project's folder layout repeats the project root's last segment (e.g. the `MyApp/MyApp/MyApp.csproj` pattern from `dotnet new`). `GetFullPath` now resolves the literal path first and only falls back to `StripRedundantRootPrefix` when nothing exists at the un-stripped target. Previously the heuristic always stripped a matching trailing segment, so legitimate nested files appeared as "File not found" with the suggested "elsewhere" path identical to the requested one.
- **`ollama signin` not launching after fresh install** — `RunOllamaSigninAsync`, `TryStartOllamaProcess`, and `AutoPullAsync` now resolve `ollama` via the new `ResolveOllamaExecutable()` helper, which falls back to canonical install paths (`%LOCALAPPDATA%\Programs\Ollama\ollama.exe`, `/opt/homebrew/bin/ollama`, `/usr/local/bin/ollama`, etc.) when bare `ollama` isn't on the running process's PATH. Fixes the silent "browser never opens" failure when MandoCode is launched in the same shell that just installed Ollama (installer PATH updates only apply to new processes).
- **First-run wizard imperative output getting repainted** — `InitializeConnectionAsync` now wraps `RunOnboardingFlowAsync` in `_setupActive = true` / `false`, suppressing `HomeView` for the entire wizard run instead of just the 401 auto-recovery path. Closes the latent VDOM redraw race that could clobber `ollama signin` URLs, error messages, or progress lines during first-run setup.

### Added
- **Auto-open browser on `ollama signin`** — `RunOllamaSigninAsync` now captures stdout/stderr, scans for the first `https://` URL Ollama prints, and calls `OpenInBrowser` directly so the sign-in page opens reliably regardless of Ollama's own browser-launch behavior. The URL is also re-emitted via `AnsiConsole.MarkupLine` as a clickable link with a "If your browser didn't open, copy the URL above" follow-up — survives any subsequent VDOM redraw and gives users a copy/paste fallback.

### UI
- **Green selection highlight in setup wizard** — `OnboardingFlow.Select` now applies `HighlightStyle(new Style(foreground: Color.Green))` to every `SelectionPrompt`, replacing Spectre's default blue. Affects the model picker, "What would you like to do?", "Sign me in now" branch, "Pick a starter model to install", and every other arrow-key choice in the wizard.

## [0.9.9] - 2026-04-26

### Onboarding overhaul

First-run is now a guided wizard instead of a static "install Ollama, run serve, pull a model, then come back" panel. Every step that *can* be auto-detected, auto-installed, or auto-recovered now is.

### Added
- **Guided first-run wizard** — auto-fires when no config exists and on `/setup`. Walks users through Ollama install → daemon start → cloud sign-in → model pick → context size, all from inside the terminal.
- **Auto-install Ollama** — wizard runs `winget install Ollama.Ollama` (Windows), `brew install ollama` (macOS), or `curl -fsSL https://ollama.com/install.sh | sh` (Linux) as a child process with inherited stdio so users see the installer's own progress and can answer UAC/license/sudo prompts directly. Auto-falls back to opening ollama.com/download in the browser if the install fails for any reason (winget missing, UAC denied, no curl on minimal Linux, etc.).
- **Auto-launch `ollama signin`** — the cloud sign-in walkthrough spawns the CLI command for the user. Browser opens to confirm, the CLI writes the local token. Closes the "browser sign-in alone isn't enough" trap that was returning 401 on first chat.
- **Auto-launch `ollama serve`** — when the daemon isn't running, the wizard offers to start it. Spectre `Status` spinner shows `Starting ollama serve... → Waiting for Ollama at <url>...` so users see live progress.
- **401 auto-recovery on chat** — if a chat response surfaces a 401, the cloud sign-in walkthrough fires immediately after the error message renders. No need to type `/setup` and re-pick the model.
- **Trailing-slash heal** — `http://localhost:11434/` is detected and silently corrected to `http://localhost:11434`. Persisted to config so the heal is permanent.
- **Wrong-port auto-fallback** — when "Start Ollama for me" succeeds but the configured URL doesn't reach the daemon (e.g. config points at `:1313` but `ollama serve` binds to `:11434`), the wizard auto-probes `http://localhost:11434` and switches if reachable. No retype required.
- **Status-aware model-list fetch** — `/api/tags` now distinguishes "user has zero models" (genuine empty) from "request itself failed" (transient daemon hiccup). Auto-retries once with delay; if the second attempt fails, surfaces a clear `/setup` recovery message instead of misrouting users with pulled models into the no-models flow.
- **Picked-model validation** — wizard runs `/api/show` against the picked model before declaring success, surfacing models listed in `/api/tags` but not actually loadable.
- **Post-pick cloud auth check** — `TestCloudAuthAsync` does a 1-token `/api/generate` call after the user picks a cloud model. Catches the case where the model is in `/api/tags` (so the heuristic says "signed in") but the daemon's actual auth token is gone.
- **Tiered local-model picker** with hardware guidance: `qwen3.5:0.8b` (CPU-only), `2b` (4 GB+ GPU), `4b` (mid-range), `9b` (8+ GB VRAM) with size/VRAM expectations spelled out. Auto-pulls the user's selection.
- **Cloud auto-pull** — when the user picks Cloud in the empty-models flow, `minimax-m2.7:cloud` is auto-pulled with a streamed progress spinner.
- **Cloud upsell** — after a successful local pull, surfaces a dim tip recommending `minimax-m2.7:cloud` as the more capable alternative (free with `ollama signin`).
- **Combined cloud/local model picker** — single screen with `(cloud)` / `(local)` badges, cloud bubbles to top, alphabetical otherwise. Replaces the old two-step "Cloud or Local? → list" flow.
- **`/model` slash command** — quick switch model + context size. Skips the rest of `/config`. Tip at the end points users to `/config` for temperature, timeout, and other settings.
- **`/setup` slash command** — guided wizard, always interactive (skips the silent fast path that `/config` would fall into when the user is trying to fix a broken state).
- **`--doctor` CLI flag** — non-interactive preflight that prints .NET runtime version, OS, dotnet tool path, Ollama CLI status, daemon reachability, models pulled, and cloud sign-in state. Exits 0 when everything's green, 1 otherwise. README now points to it as the troubleshooting target.
- **PATH-refresh detection on Windows** — `IsOllamaCliInstalled` falls back to checking canonical install paths (`%LOCALAPPDATA%\Programs\Ollama\ollama.exe`, `/opt/homebrew/bin/ollama`, `/usr/local/bin/ollama`, etc.) when `where`/`which` fails. The wizard detects a fresh Ollama install without users having to relaunch mandocode.
- **Inline color tags** — new `<red>` / `<green>` / `<yellow>` / `<cyan>` HTML tag handlers in `MarkdownHtmlRenderer` for chat error responses. The 401 error now renders the `Error:` header in red and the recommended action in green; backticked `ollama signin` keeps its existing purple inline-code styling.
- **Educational intros** on temperature and max-tokens picker steps — explain what each setting actually does, the relationship between max-tokens and the model's context window, and per-tier usage examples.

### UI
- **k-notation labels** in the max-tokens picker (`32k`, `64k`, `128k`, `200k`) replacing raw token numbers (`32768`, etc).
- **Current-value highlighting** — picker reorders so the user's existing setting (or 32k for fresh installs) appears at the top with a `← current` marker. Spectre's `SelectionPrompt` doesn't support default-selection natively, so the workaround is positional reordering.
- **VDOM-aware text input for URL entry** in `/setup` and `/config` step 1 — uses RazorConsole's `<TextInput>` instead of Spectre's `TextPrompt`, which was dropping keystrokes alongside the live VDOM render loop. Pre-filled with the current URL (`press Enter to keep current`) so users don't have to retype.
- **`HomeView` Razor component** — extracted the dynamic info block (static info + connection state + ready/help) into its own component so it can be cleanly hidden via `@if (!_setupActive)` during `/setup` and the 401 auto-recovery walkthrough, preventing VDOM redraws from stomping on the wizard's imperative output.
- **Runtime version on banner** — startup line now includes `Runtime: .NET 8.0.x` so users always know the runtime they're on (also reported by `--doctor`).
- **Help table reorganized** — `/setup` and `/model` rows added next to `/config`, with descriptions disambiguated so users can tell which command does what.

### Changed
- **Default cloud model** bumped from `minimax-m2.5:cloud` → `minimax-m2.7:cloud` everywhere (config defaults, `CreateDefault`, `GetEffectiveModelName` fallback, README, `/learn` content, system prompt, `/config` examples, error messages).
- **Default `MaxTokens`** bumped from 4k → 32k for new installs. Existing configs with explicit values are preserved.
- **`MaxMaxTokens`** lowered from 256k → 200k after testing showed many cloud models hit a practical limit closer to 200k once system prompts, tool definitions, and response budget are accounted for. Existing configs with 256k saved are clamped to 200k on next load.
- **README install section** rewritten — compact Prerequisites block (.NET 8 SDK + Ollama links), single install command (`dotnet tool install -g MandoCode`), new Troubleshooting section pointing at `--doctor`. Per-OS install matrix removed in favor of letting the wizard handle install.
- **16+ failure messages** across the app now consistently surface `/setup` and `/retry` as recovery paths.
- **`/setup` always runs the wizard interactively** — skips the silent fast path that `/config` would take when everything looks superficially fine, so users explicitly running `/setup` always get the wizard (rather than a no-op that lands them back at the same broken state).
- **Cloud sign-in walkthrough** — dropped the misleading "Open the sign-in page for me" button (sent users to website-only sign-in, which doesn't authenticate the local daemon). Replaced with explicit messaging that `ollama signin` is a CLI command, plus the new "Sign me in now" auto-run option.
- **Cloud sign-in heuristic** — `CheckCloudSignInAsync` now returns `Unknown` (instead of `NotSignedIn`) when the daemon is reachable but no `:cloud` tags are visible, since pulled cloud models stick around in `/api/tags` after sign-out and the heuristic can't distinguish "no cloud models yet" from "signed out". Wizard treats `Unknown` and `NotSignedIn` the same way (offer sign-in walkthrough) but with softer copy.

### Fixed
- **Trailing-slash bug on Ollama URL** — config like `http://localhost:11434/` no longer breaks model detection. Probe heals it silently; persisted to config.
- **Misleading "Couldn't start Ollama" error** — when `Process.Start("ollama", "serve")` succeeded but the configured URL didn't reach the daemon (port mismatch), the wizard previously falsely blamed the start. Now distinguishes "process didn't launch" from "process launched but URL unreachable" with an accurate hint.
- **`<Markup>` Razor component bracket markup** — the inline VDOM render block was using `[yellow]…[/]` style inside `<Markup Content="...">`, which renders as literal text (RazorConsole's `<Markup>` uses `Foreground`/`Background` props for color, not bracket parsing). Replaced with proper Foreground props so failure-state lines actually render in color.
- **`LearnContent.Display()` double-render** — was being called inside the `else if (!_isConnected)` render block, which fired on every `StateHasChanged`. Removed from the render path; `/learn` slash command still works as the explicit way to see the content.

### New & changed slash commands
| Command | Status | Description |
|---|---|---|
| `/setup` | New | Guided wizard — reconnect to Ollama or pick a different model. Always interactive. |
| `/model` | New | Quick switch — pick a different model + context size. |
| `/config` | Updated | Adjust settings — model, temperature, max tokens, timeout, ignore dirs. Description disambiguated from `/setup`. |
| `/help` | Updated | New `/setup` and `/model` rows; reorganized to group setup/model commands. |

### Files
- **New**: `Components/HomeView.razor`, `Services/OllamaSetupHelper.cs`, `Services/OnboardingFlow.cs`, `tests/OllamaSetupHelperTests.cs`, `tests/MandoCodeConfigOnboardingTests.cs`
- **Modified**: `Components/App.razor`, `Components/HelpDisplay.razor`, `Models/MandoCodeConfig.cs`, `Models/SlashCommands.cs`, `Models/LearnContent.cs`, `Models/SystemPrompts.cs`, `Services/AIService.cs`, `Services/ConfigurationWizard.cs`, `Services/MarkdownHtmlRenderer.cs`, `Program.cs`, `README.md`

### Test coverage
183/183 tests passing. New tests cover URL probe slash-heal, `BuildUrl` permutations, no-daemon failure modes, `HasCompletedOnboarding` defaults, endpoint-preservation under `ValidateAndClamp`, and `DefaultCloudModel` constant pinning.

### Breaking changes
- Configs with `MaxTokens > 200k` (i.e. saved 256k) get clamped to 200,800 on next load. Picker shows 32k highlighted next time `/config` or `/model` opens.
- Configs without an explicit `maxTokens` key now default to 32k instead of 4k. Configs with `"maxTokens": 4096` are unaffected.

## [0.9.8] - 2026-04-25

### Added
- **MCP (Model Context Protocol) support** — MandoCode can now connect to any MCP server (stdio or remote HTTP/SSE) at startup and expose its tools to the model alongside the built-in plugins. Config shape mirrors Claude Desktop's `mcpServers` block, so snippets from any MCP server's README drop in unchanged. Static bearer tokens via `headers` work; OAuth-only servers can be reached through the `npx mcp-remote` wrapper. First call of each `(server, tool)` pair prompts for approval (reuses the existing diff-approval UX); servers list their tools under an `mcp_<server>` plugin. New commands: `/mcp` (status + tool counts per server), `/mcp add` (interactive wizard that adds a server without hand-editing JSON — uses RazorConsole's native `TextInput`/`Select` so it stays compatible with the VDOM render loop), `/mcp remove <name>`, `/mcp tools [server]`, `/mcp-reload` (restart and re-register). New config keys: `enableMcp` (master switch, default true) and `mcpServers` (empty by default).
- **Skills** — user-defined skill packs that the model can auto-invoke based on name and short description. A skill is a folder containing a `SKILL.md` file (instructions, optional scripts, optional examples). `SkillLoader` scans two directories at startup: a user-global `~/.mandocode/skills/` and a project-local `./.mandocode/skills/`, with project skills overriding user skills of the same name. Loaded skill names + one-line descriptions are injected into the system prompt as a "skill index" so the model knows what's available; when relevant, the model calls the new `load_skill(name)` Semantic Kernel function (in the `Skills` plugin) to retrieve the full instructions on demand — keeps the system prompt small even with dozens of installed skills. New `/skills` slash command lists installed skills and surfaces setup instructions when none are present. Config: `userSkillsDirectory` and `projectSkillsDirectory` (both override the defaults; project dir is auto-discovered by walking up from the project root looking for an existing `.mandocode/skills/`).
- **Configurable markdown render timeout** — new `markdownRenderTimeoutSeconds` config key (default 60, range 5–300). Large tool-grounded responses (MCP output, many tables, many code blocks) can legitimately take 30–60 seconds to render; the previous hardcoded 30s guard fell back to raw text too eagerly. Raise via `mandocode --config set renderTimeout 120`.
- **Reusable VDOM wizard primitives** — `WizardPromptTextAsync`, `WizardPromptSelectAsync`, `WizardConfirmAsync` in `App.razor` are native RazorConsole flows that future wizards (config, diff approvals) can adopt instead of Spectre's `TextPrompt`/`SelectionPrompt`, which conflict with the VDOM render loop on Windows.
- **Propose-plan tool** — models self-classify multi-step requests via a `propose_plan` Semantic Kernel function. Strongly-typed `PlanStepProposal[]` args replace text parsing; the filter intercepts the call and hands off to the approval UI via `PlanHandoff`.
- **Per-turn tool-call circuit breakers** — `InvocationScope` tracks duplicate-read detection (with write-invalidation) and a result-char budget, catching runaway tool loops before they overflow the provider's context window.
- **Auto-continuation** — when the tool-result budget is exhausted, the assistant's text response acts as implicit compaction and the turn auto-continues with a fresh scope. Config: `enableAutoContinuation`, `maxAutoContinuations`.
- **Synthetic-summary recovery** — on provider `context window exceeds` errors, both plan steps and direct chats compact their history via `SynthesizeHistorySummary` / `CompactChatHistoryAsync` and retry automatically, instead of dying mid-step.
- **Shell-aware system prompt** — `ShellEnvironment` detects cmd.exe vs bash at startup and appends OS-specific rules so the model stops emitting `head`/`grep`/`cat` on Windows. Prefers MandoCode's own `read_file_contents` / `search_text_in_files` / `list_files_match_glob_pattern` over shelling out.
- **Config keys**: `requestTimeoutMinutes` (default 15, range 1–60), `toolResultCharBudget` (default 100k, range 50k–4M), `enableAutoContinuation` (default true), `maxAutoContinuations` (default 3, range 0–10).
- **Clearer overflow error** — when recovery can't rescue the turn (e.g. max continuations hit), `FormatErrorMessage` now detects context-overflow patterns and returns an actionable message (`/clear`, lower budget, switch model) instead of "make sure Ollama is running".
- **Streaming `execute_command` with idle-based timeout** — the `execute_command` tool no longer buffers stdout/stderr until the process exits. Output is now streamed line-by-line via `OutputDataReceived`/`ErrorDataReceived` handlers, with each line piped to the spinner's live activity row (`$ <cmd> → <latest line>`). The hardcoded 30s wall-clock timeout has been replaced by a 30-second **idle** timeout (kills only after 30s of *no new output*) plus a 10-minute hard ceiling. A long but progressing build (`dotnet build`, `npm install`, full test runs) now runs to completion as long as it keeps emitting output; a genuinely hung process still dies at 30s of silence. On kill, the LLM gets a richer message — `Killed: idle 30s with no output. Elapsed: 47s. Last line: …` plus the partial output captured so far — instead of `"Error: Command timed out after 30 seconds."`.

### UI
- **Spinner shows elapsed time** — long waits now display `Defragging drives... · 2m 15s` so it's clear the model is still working vs. frozen.
- **Rotating spinner messages** — the random "fun" status message now rotates every 15s during a single wait; previously it was picked once and never changed.
- **Line-clear before redraw** — spinner uses `\x1b[2K` before each frame so variable-length elapsed text (`9s` → `10s`, `59s` → `1m 0s`) doesn't leave stale chars behind.
- **New plan approval UI** — `HandleProposedPlanAsync` replaces `HandlePlannedExecutionAsync`. Triggered mid-conversation when the model calls `propose_plan`; no more separate "Analyzing request and creating plan..." spinner phase. Three choices: *Execute plan* / *Reject (answer without a plan)* / *Cancel request*.
- **Inline auto-continuation markers** — when the tool-result budget fires, the user sees `⟳ Auto-continuing (1/3) — tool budget reset.` inline in the response stream, so the automatic restart is visible rather than silent.
- **Inline overflow-recovery markers** — when the provider rejects the request, the user sees `⚠ Provider rejected request (context window full). Restarting step with a compacted summary (1/3).` instead of a raw Ollama stack trace.
- **Config display updated** — `mandocode --config show` and the `/config` "View current configuration" panel now include `Request Timeout`, `Tool Result Budget`, and `Auto-Continuation` rows.
- **Wizard** — `ConfigurationWizard` has a new "Per-Request Timeout" step (step 5), and the summary table gained a `Request Timeout` row.
- **Live shell-command activity** — `SpinnerService` gained `UpdateActivity(string?)` so callers can refresh the dim line above the spinner mid-spin. `ExecuteCommand` calls it on every streamed line, giving the same "kinda like web search" status feedback for shell commands. On `Stop()`, if the activity was ever live-updated during the spin, the final line is preserved in scrollback (`$ dotnet run → Build succeeded.`) instead of being cleared along with the spinner — so you can scroll back and see what the last meaningful output was.
- **Tighter markdown / HTML rendering** — the markdown renderer and HTML parser were reworked to produce noticeably tighter output. Old style was too broad in the line spacing it emitted, which made dense responses (tables, nested bullets, multi-section technical answers) hard to scan. Headings, bullet points, and section breaks now render with consistent compact spacing, plus a refreshed color palette for the UI. Affects every assistant response that uses markdown — i.e., almost all of them.

### Changed
- Default per-request timeout raised from 5 min to 15 min, now configurable via `--config set timeout <N>`.
- Task planning routes through the `propose_plan` tool instead of a separate `GetPlanAsync` round-trip. The heuristic `TaskPlannerService.RequiresPlanning` is trimmed to two near-zero-false-positive signals (3+ numbered items or >400 chars) and only exists as a directive nudge for models that won't self-invoke the tool.
- `AIService` constructor now takes `PlanHandoff`. DI registration updated in `Program.cs`.
- `FileSystemPlugin` constructor now takes an optional `SpinnerService` (passed by `AIService` so streamed shell output can update the live activity row). `AIService` constructor signature gained `SpinnerService spinner` as its final parameter; DI registration in `Program.cs` resolves the singleton and threads it through.

### Removed
- `AIService.GetPlanAsync` and `SystemPrompts.TaskPlannerPrompt` — replaced by the tool-call path.
- ~300 lines of text-based plan parsers (`TryParseStructuredFormat`, `TryParseJsonFormat`, `TryParseLegacyFormat`, `TryParseNumberedListFormat`, `TryParseGenericStepFormat`) and heuristic verb/scope/question-word lists in `TaskPlannerService`.
- `HandlePlannedExecutionAsync` in `App.razor` — replaced by slimmer `HandleProposedPlanAsync` callback wired through `PlanHandoff`.

### Fixed
- Plan steps arriving with empty descriptions/instructions — `PlanStepProposal` record params now use camelCase (`description`, `instruction`) to match the JSON the model emits. PascalCase caused Semantic Kernel to deserialize the outer array but silently drop every inner string.
- `FromProposals` now filters fully-empty proposals and mirrors single-populated fields so the approval UI never shows a plan of empty steps.
- **Paste with newlines no longer auto-submits** — pasting multi-line content (or any string containing `\r`/`\n`) into the prompt was triggering a premature Enter/submit before the user could finish editing. Paste now preserves the buffer for explicit submission.
- **Keystrokes during diff approval no longer get dropped** — when the approval flow asked for additional info/instructions before approving a file write, individual keystrokes were being silently swallowed by the parent input loop. The approval prompt now owns its keystrokes for the duration of the prompt.

## [0.9.6] - 2026-04-06

### Added
- **Unit test project** with 65 tests covering `InputStateMachine` and `DiffService`
  - Text input, cursor movement, backspace/delete, submit
  - Command autocomplete filtering, dropdown navigation, accept/dismiss
  - Command history navigation with saved input restoration
  - Paste handling with newline-to-space conversion
  - Static helper tests (`IsCommand`, `GetCommandName`) using parameterized `[Theory]` tests
  - Diff computation for new files, modifications, deletions, identical content
  - Line ending normalization (Windows `\r\n`, old Mac `\r`)
  - Large file fallback with sampled diffs
  - Context collapse with configurable context lines
- **Empty response recovery** — when the model returns blank (context overflow), MandoCode now shows a helpful message instead of freezing with a blank screen
- **Rendering timeout guard** — markdown rendering runs with a 30-second timeout and a "Rendering..." spinner after 1 second, preventing permanent freezes on large responses. Falls back to raw text if rendering exceeds the limit.

### Fixed
- **Timeout retry deadlock** — when a request timed out (5-minute limit), `RetryPolicy` was treating the timeout as a transient error and retrying the entire request including all file reads. With 2 retries, this could silently hang for up to 15 minutes. Now the cancellation token is properly passed to `RetryPolicy` so timeouts fail fast.
- **Silent exception suppression** — replaced 6 bare `catch { }` blocks with `catch (Exception ex)` logging to `Debug.WriteLine` across `TerminalThemeService`, `App.razor`, `FileSystemPlugin`, `FunctionInvocationFilter`, and `ShellCommandHandler`
- **Shell command injection surface** — `ShellCommandHandler` and `FileSystemPlugin` now use `ProcessStartInfo.ArgumentList` for proper argument escaping instead of manual string concatenation with `cmd.Replace("\"", "\\\"")`
- **Inconsistent config validation** — `Program.cs` accepted any `maxTokens > 0` while `ValidateAndClamp()` enforced `[256, 131072]`. All validation now uses centralized constants and helpers on `MandoCodeConfig`

### Changed
- Config validation constants (`MinTemperature`, `MaxTemperature`, `MinMaxTokens`, `MaxMaxTokens`) and helpers (`IsValidTemperature`, `IsValidMaxTokens`) are now defined once on `MandoCodeConfig` and referenced by `Program.cs`, `ConfigurationWizard.cs`, and `ValidateAndClamp()`
