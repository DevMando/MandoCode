using System.Text.Json.Serialization;

namespace MandoCode.Acp.Protocol;

public sealed record CreateTerminalRequest : AcpObject
{
    [JsonPropertyName("sessionId")] public string SessionId { get; set; } = "";
    [JsonPropertyName("command")] public string Command { get; set; } = "";
    [JsonPropertyName("args")] public IReadOnlyList<string> Args { get; set; } = [];
    [JsonPropertyName("cwd")] public string? Cwd { get; set; }
    [JsonPropertyName("env")] public IReadOnlyList<EnvVariable> Env { get; set; } = [];
    [JsonPropertyName("outputByteLimit")] public ulong? OutputByteLimit { get; set; }
}
public sealed record CreateTerminalResponse : AcpObject
{
    [JsonPropertyName("terminalId")] public string TerminalId { get; set; } = "";
}
public record TerminalRequest : AcpObject
{
    [JsonPropertyName("sessionId")] public string SessionId { get; set; } = "";
    [JsonPropertyName("terminalId")] public string TerminalId { get; set; } = "";
}
public sealed record TerminalOutputRequest : TerminalRequest;
public sealed record WaitForTerminalExitRequest : TerminalRequest;
public sealed record KillTerminalCommandRequest : TerminalRequest;
public sealed record ReleaseTerminalRequest : TerminalRequest;
public record TerminalExitStatus : AcpObject
{
    [JsonPropertyName("exitCode")] public uint? ExitCode { get; set; }
    [JsonPropertyName("signal")] public string? Signal { get; set; }
}
public sealed record TerminalOutputResponse : AcpObject
{
    [JsonPropertyName("output")] public string Output { get; set; } = "";
    [JsonPropertyName("truncated")] public bool Truncated { get; set; }
    [JsonPropertyName("exitStatus")] public TerminalExitStatus? ExitStatus { get; set; }
}
public sealed record WaitForTerminalExitResponse : TerminalExitStatus;
public sealed record KillTerminalCommandResponse : AcpObject;
public sealed record ReleaseTerminalResponse : AcpObject;
