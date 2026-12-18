using System.Runtime.InteropServices;

namespace MandoCode.Services;

// Use the exact argument and return types for each Objective-C message, including
// float volume on Apple Silicon. The allocated player is owned until Dispose.
internal sealed partial class MacPlayback : ITrackPlayback
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private static readonly Lazy<nint> Framework = new(() =>
        NativeLibrary.Load("/System/Library/Frameworks/AVFoundation.framework/AVFoundation"));
    private nint _player;

    internal MacPlayback(string path)
    {
        _ = Framework.Value;
        using var pool = new Pool();
        nint name = StringMessage(Class("NSString"), Selector("stringWithUTF8String:"), path);
        nint url = ObjectMessage(Class("NSURL"), Selector("fileURLWithPath:"), name);
        nint instance = Message(Class("AVAudioPlayer"), Selector("alloc"));
        _player = Init(instance, Selector("initWithContentsOfURL:error:"), url, 0);
        if (_player == 0) throw new InvalidOperationException("macOS could not open this MP3.");
    }

    public void Play()
    {
        using var pool = new Pool();
        if (BoolMessage(_player, Selector("play")) == 0)
            throw new InvalidOperationException("macOS could not play this track.");
    }

    public void Pause() { using var pool = new Pool(); VoidMessage(_player, Selector("pause")); }
    public void Resume() => Play();
    public void SetVolume(float volume) { using var pool = new Pool(); FloatMessage(_player, Selector("setVolume:"), volume); }
    public bool HasEnded
    {
        get { using var pool = new Pool(); return BoolMessage(_player, Selector("isPlaying")) == 0; }
    }

    public void Dispose()
    {
        using var pool = new Pool();
        VoidMessage(_player, Selector("stop"));
        VoidMessage(_player, Selector("release"));
        _player = 0;
    }

    private sealed class Pool : IDisposable
    {
        private readonly nint _pool = Message(Class("NSAutoreleasePool"), Selector("new"));
        public void Dispose() => VoidMessage(_pool, Selector("drain"));
    }

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);
    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Message(nint target, nint selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint StringMessage(nint target, nint selector, string value);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint ObjectMessage(nint target, nint selector, nint value);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Init(nint target, nint selector, nint url, nint error);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial byte BoolMessage(nint target, nint selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void VoidMessage(nint target, nint selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void FloatMessage(nint target, nint selector, float value);
}
