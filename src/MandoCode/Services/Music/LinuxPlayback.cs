using System.Runtime.InteropServices;

namespace MandoCode.Services;

internal sealed partial class LinuxPlayback : ITrackPlayback
{
    private const string Gst = "libgstreamer-1.0.so.0";
    private const int Null = 1, Paused = 3, Playing = 4;
    private const uint EndOfStream = 1, Error = 2;
    private static readonly Lazy<bool> Initialized = new(Initialize);

    private nint _player;
    private nint _bus;

    private static bool Initialize()
    {
        try { return gst_init_check(0, 0, 0) != 0; }
        catch (DllNotFoundException ex)
        {
            throw new InvalidOperationException(
                "Install GStreamer 1.0 with playback, MP3 decoding and audio output plugins.", ex);
        }
    }

    internal LinuxPlayback(string path)
    {
        if (!Initialized.Value) throw new InvalidOperationException("GStreamer initialization failed.");
        _player = gst_element_factory_make("playbin", 0);
        if (_player == 0) throw new InvalidOperationException("Install GStreamer playback plugins.");
        try
        {
            _bus = gst_element_get_bus(_player);
            if (_bus == 0) throw new InvalidOperationException("No GStreamer message bus.");
            // Separate property values keep filenames out of the pipeline grammar.
            gst_util_set_object_arg(_player, "flags", "audio");
            gst_util_set_object_arg(_player, "uri", new Uri(path).AbsoluteUri);
        }
        catch { Dispose(); throw; }
    }

    public void Play() => ChangeState(Playing);
    public void Resume() => Play();
    public void Pause() => ChangeState(Paused);
    public void SetVolume(float volume) => gst_stream_volume_set_volume(_player, 0, volume);

    private void ChangeState(int state)
    {
        if (gst_element_set_state(_player, state) == 0)
            throw new InvalidOperationException("GStreamer could not change playback state.");
    }

    public bool HasEnded
    {
        get
        {
            nint message = gst_bus_pop_filtered(_bus, EndOfStream | Error);
            if (message == 0) return false;
            try
            {
                if (gst_message_has_name(message, "GstMessageError") != 0)
                    throw new InvalidOperationException("Check the MP3, GStreamer codecs and audio output.");
                return true;
            }
            finally { gst_message_unref(message); }
        }
    }

    public void Dispose()
    {
        if (_player == 0) return;
        gst_element_set_state(_player, Null);
        if (_bus != 0) gst_object_unref(_bus);
        gst_object_unref(_player);
        _player = _bus = 0;
    }

    [LibraryImport(Gst)] private static partial int gst_init_check(nint argc, nint argv, nint error);
    [LibraryImport(Gst, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint gst_element_factory_make(string factory, nint name);
    [LibraryImport(Gst)] private static partial nint gst_element_get_bus(nint player);
    [LibraryImport(Gst, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void gst_util_set_object_arg(nint obj, string property, string value);
    [LibraryImport(Gst)] private static partial int gst_element_set_state(nint player, int state);
    [LibraryImport(Gst)] private static partial nint gst_bus_pop_filtered(nint bus, uint types);
    [LibraryImport(Gst, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int gst_message_has_name(nint message, string name);
    [LibraryImport(Gst)] private static partial void gst_message_unref(nint message);
    [LibraryImport(Gst)] private static partial void gst_object_unref(nint obj);
    [LibraryImport("libgstaudio-1.0.so.0")]
    private static partial void gst_stream_volume_set_volume(nint player, int format, double volume);
}
