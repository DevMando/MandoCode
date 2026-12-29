using System.Runtime.InteropServices;

namespace MandoCode.Services;

// The service serializes every operation, including completion checks and disposal.
internal interface ITrackPlayback : IDisposable
{
    void Play();
    void Pause();
    void Resume();
    void SetVolume(float volume);
    bool HasEnded { get; }
}

internal static class TrackPlayback
{
    internal static ITrackPlayback Open(string path)
    {
        path = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows()) return new WindowsMciPlayback(path);
        if (OperatingSystem.IsMacOS()) return new MacPlayback(path);
        if (OperatingSystem.IsLinux()) return new LinuxPlayback(path);
        throw new PlatformNotSupportedException("Music requires Windows, Linux or macOS.");
    }
}

// MCI's MPEG driver handles MP3 decoding. Never pass user text as an MCI command.
internal sealed partial class WindowsMciPlayback : ITrackPlayback
{
    private readonly string _alias = $"mc{Guid.NewGuid():N}";
    private bool _closed;

    internal WindowsMciPlayback(string path)
    {
        if (path.Contains('"') || path.Contains('\r') || path.Contains('\n'))
            throw new ArgumentException("Invalid MP3 filename.", nameof(path));
        Send($"open \"{path}\" type mpegvideo alias {_alias}");
    }

    public void Play() => Send($"play {_alias}");
    public void Pause() => Send($"pause {_alias}");
    public void Resume() => Send($"resume {_alias}");
    public void SetVolume(float volume) =>
        Send($"setaudio {_alias} volume to {(int)MathF.Round(volume * 1000)}");

    public bool HasEnded => Send($"status {_alias} mode").Equals("stopped", StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        Send($"close {_alias}");
    }

    private static unsafe string Send(string command)
    {
        char* buffer = stackalloc char[256];
        buffer[0] = '\0';
        uint code = SendString(command, buffer, 256, 0);
        if (code != 0)
        {
            string operation = command[..command.IndexOf(' ')];
            string message = GetError(code, buffer, 256) != 0 ? new string(buffer) : "Unknown Windows audio error";
            throw new InvalidOperationException($"MCI {operation} ({code & 0xffff}): {message}");
        }
        return new string(buffer);
    }

    [LibraryImport("winmm.dll", EntryPoint = "mciSendStringW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial uint SendString(string command, char* result, uint length, nint callback);

    [LibraryImport("winmm.dll", EntryPoint = "mciGetErrorStringW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial int GetError(uint code, char* result, uint length);
}
