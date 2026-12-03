namespace MandoCode.Services;

/// <summary>Separate case-insensitive dispatch from verbatim command arguments.</summary>
public sealed record CliCommand(string Name, string Arguments, string DispatchText)
{
    public static CliCommand Parse(string input)
    {
        var raw = input.TrimStart();
        if (!raw.StartsWith('/')) throw new ArgumentException("Expected a slash command.", nameof(input));
        raw = raw[1..].Trim();
        var space = raw.IndexOf(' ');
        var name = space < 0 ? raw.ToLowerInvariant() : raw[..space].ToLowerInvariant();
        var arguments = space < 0 ? string.Empty : raw[(space + 1)..].Trim();
        var canonical = name switch { "acp-agent" => "agent-acp", "acp-agent-mode" => "agent-acp-mode", _ => name };
        var dispatch = canonical == name ? InputStateMachine.GetCommandName(input) : canonical + (arguments.Length == 0 ? "" : " " + arguments.ToLowerInvariant());
        return new(canonical, arguments, dispatch);
    }
}

internal enum CliCommandResult { Continue, Exit }
