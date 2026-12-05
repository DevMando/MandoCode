namespace MandoCode.Services;

/// <summary>Owned by the application host, so component remounts never replay the launch intro.</summary>
public sealed class StartupIntroState(bool enabled)
{
    private int _started;
    public bool TryBegin() => enabled && Interlocked.Exchange(ref _started, 1) == 0;
}
