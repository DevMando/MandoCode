# Contributing to MandoCode

Thank you for helping build MandoCode! Bug reports, documentation, testing, accessibility improvements, and code contributions are all welcome. You do not need to arrive with a finished implementation to join the conversation.

These guidelines follow the approach of [RazorConsole's contribution guide](https://github.com/RazorConsole/RazorConsole/blob/main/CONTRIBUTING.md), adapted to MandoCode's workflows and repository conventions.

## Before you start

- Search existing issues and pull requests to avoid duplicate work.
- For a new feature, substantial refactor, or larger change, open an issue first and discuss the approach with the maintainer before investing in the implementation. Include the user problem, proposed behavior, and any compatibility concerns.
- Small fixes, documentation corrections, and focused improvements can go straight to a pull request. Link an existing issue when there is one.
- If you want to work on an issue, leave a comment so others know. A feature request is an invitation to discuss the direction, not an assignment to its author.

## Report a bug or suggest a feature

Use the [bug report](https://github.com/DevMando/MandoCode/issues/new?template=bug-report.yml) or [feature request](https://github.com/DevMando/MandoCode/issues/new?template=feature-request.yml) form.

For a bug, provide reproducible steps, expected and actual behavior, and your environment: MandoCode version, operating system, terminal, and .NET version. For model or agent problems, include the Ollama model or ACP agent and adapter version. Screenshots, a short recording, or a minimal reproduction help with UI issues.

Remove API keys, authentication tokens, private code, and other sensitive information from logs, screenshots, and configuration excerpts.

## Set up development

Install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and Git. MandoCode currently targets `net10.0`.

Fork the repository, clone your fork, and create a branch from current `main`:

```bash
git clone https://github.com/<your-username>/MandoCode.git
cd MandoCode
git remote add upstream https://github.com/DevMando/MandoCode.git
git fetch upstream
git switch -c fix/describe-the-problem upstream/main
dotnet restore MandoCode.sln
dotnet build MandoCode.sln -c Release
```

To run the CLI against a project:

```bash
dotnet run --project src/MandoCode/MandoCode.csproj -- /path/to/your/project
```

Interactive native-agent checks need Ollama and a suitable model. Live ACP checks need a registered adapter and the external agent's own authentication. The automated suite uses controlled dependencies and a mock ACP agent; it does not require a paid model account.

See [README setup](README.md#install), [ACP setup](README.md#external-agents-acp), and the [testing guide](docs/testing.md).

## Branches, commits, and pull requests

### Branch names

Use a short, descriptive name with one of these prefixes:

| Prefix | Use |
|--------|-----|
| `feature/` | New functionality |
| `improvement/` | Better behavior or usability |
| `fix/` | A focused correction |
| `bug/` | Work addressing a reported bug |
| `chore/` | Documentation, dependencies, tooling, or housekeeping |

Examples: `feature/acp-session-search`, `fix/prompt-focus-after-close`, or `chore/contribution-guidelines`. Do not use `codex/` for contribution branches.

### Commits

Keep commits focused and descriptive so the history explains each meaningful update. Use a concise subject and, when useful, a body explaining the problem, resulting behavior, and important tradeoffs. Separate unrelated fixes, refactors, and documentation work when they can be reviewed independently.

### Pull request titles and descriptions

Start the title with `Feature:`, `Improvement:`, `Fix:`, `Bug:`, or `Chore:`, followed by a concrete description. For example: `Fix: restore prompt focus after closing an agent`.

Write the description so a technical program manager can understand the user problem and result without knowing the implementation. Include:

- What was wrong or what the user needed.
- What changes for the user, with a before/after example when helpful.
- Related issues and any limitations or compatibility concerns.
- The checks you ran and their results. Clearly state anything you could not test.
- Screenshots or a short recording for visible UI changes when practical.

Keep each PR focused on one change. Be available for questions and review feedback. Use a draft PR when you want early feedback on work in progress. A maintainer reviews and merges accepted contributions.

## Code and design expectations

Follow the conventions in the surrounding code and the [readability guide](docs/code-readability.md).

- Use four-space indentation, meaningful names, nullable annotations, and file-scoped namespaces where appropriate.
- Keep components and services grouped by responsibility. See the [component guide](src/MandoCode/Components/README.md) and [pane architecture](docs/cli-agent-panes.md).
- Use asynchronous APIs for asynchronous work. Preserve cancellation, disposal, and process cleanup. Use `ConfigureAwait(false)` where appropriate in reusable library code, without losing the UI dispatcher context in components.
- Explain non-obvious ownership, ordering, compatibility, and recovery rules in comments. Document public contracts and important failure behavior.
- Preserve per-agent conversations, drafts, project directories, approvals, and background work when changing workspace or pane behavior.
- Respect the native/ACP boundary: external agents own their runtime and permissions. Keep protocol and transport concerns separate from UI code.
- Keep credentials out of source control, fixtures, transcripts, and diagnostic output.

Format the files you change using the repository's existing style. Avoid unrelated formatting across the repository.

## Validate your changes

For code changes, run the Release suite before submitting:

```bash
dotnet test tests/MandoCode.Tests/MandoCode.Tests.csproj -c Release -f net10.0
```

Add or update meaningful regression coverage for changed behavior. Focus, keyboard, lifecycle, rendering, and cancellation changes need checks for the affected interactions. Prefer observable outcomes and bounded waits over fixed delays. See [testing guidance](docs/testing.md) for categories, renderer harnesses, stability checks, and the interactive smoke checklist.

For UI changes, also test in a real terminal. Check typing, navigation, focus restoration, narrow/wide resizing, multiple agents, and workspace switching as relevant. Record your terminal and OS; automated component checks do not establish every terminal's behavior.

CI runs the full suite and repeated component checks on Windows and Linux. Report local results accurately; a Windows-only check does not establish Linux compatibility. Investigate failed checks before asking for a merge.

Documentation-only or media-only changes do not need an application test run. Check links, examples, image paths, and formatting, and say what you verified.

## Documentation and changelog

Update the README or relevant documentation for changes to user-facing behavior, configuration, commands, or architecture. Keep examples aligned with the implementation.

Add a concise entry under `Unreleased` in [the changelog](docs/CHANGELOG.md) for notable user-facing changes. If that section does not exist, add it above the latest release. Describe the resulting behavior in the existing changelog style. Leave released entries and version numbers unchanged unless the maintainer has asked for a correction.

## Working together

Be respectful, constructive, and welcoming. Discuss the code and its effects, and give contributors room to ask questions and learn.

AI-assisted contributions are welcome. The contributor remains responsible for understanding the change, verifying it, and responding to review feedback. Include relevant limitations in the PR rather than treating generated code or test output as proof by itself.

Contributions are made under MandoCode's [MIT license](LICENSE). Preserve applicable notices when reusing code or assets.

Thank you for contributing your time and ideas to MandoCode!
