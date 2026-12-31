using MandoCode.Models;
using MandoCode.Services;
using Xunit;

namespace MandoCode.Tests;

public class MusicPlayerServiceTests
{
    private static MusicTrackInfo Track(string file) => new() { Genre = "lofi", FilePath = file };

    [Fact]
    public void PausedAndStoppedTracksCannotAdvance()
    {
        var opened = new List<FakePlayback>();
        using var service = new MusicPlayerService(new MandoCodeConfig(), [Track("a.mp3"), Track("b.mp3")],
            path => { var playback = new FakePlayback(path); opened.Add(playback); return playback; });
        Assert.True(service.Play());
        var first = Assert.Single(opened);
        Assert.True(first.Playing);
        service.SetVolume(2);
        Assert.Equal(1f, first.Volume);
        service.TogglePause();
        Assert.False(first.Playing);
        first.Ended = true;
        service.PollPlayback();
        Assert.Single(opened);
        service.TogglePause();
        Assert.True(first.Playing);
        service.PollPlayback();
        Assert.Equal(2, opened.Count);
        Assert.NotEqual(first.Path, opened[1].Path);
        Assert.True(first.Disposed);
        opened[1].Ended = true;
        service.Stop();
        service.PollPlayback();
        Assert.True(opened[1].Disposed);
        Assert.Null(service.CurrentTrack);
        Assert.Equal(2, opened.Count);
    }

    [Fact]
    public void EmbeddedCopyIsRemovedEvenIfOpeningFails()
    {
        var resource = typeof(MusicPlayerService).Assembly.GetManifestResourceNames()
            .First(name => name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase));
        string? copy = null;
        bool existed = false;
        using var service = new MusicPlayerService(new MandoCodeConfig(),
            [new MusicTrackInfo { Genre = "lofi", ResourceName = resource }],
            path =>
            {
                copy = path;
                existed = File.Exists(path) && new FileInfo(path).Length > 0;
                throw new InvalidOperationException("No device");
            });
        Assert.False(service.Play());
        Assert.True(existed);
        Assert.False(File.Exists(copy));
        Assert.False(service.AudioAvailable);
        Assert.Contains("No device", service.AudioError ?? "");
    }

    [Fact]
    public void OneTrackRepeatsAndDisposalStopsPolling()
    {
        var opened = new List<FakePlayback>();
        using var service = new MusicPlayerService(new MandoCodeConfig(), [Track("a.mp3")],
            path => { var playback = new FakePlayback(path); opened.Add(playback); return playback; });
        Assert.True(service.Play());
        opened[0].Ended = true;
        service.PollPlayback();
        Assert.Equal(2, opened.Count);
        service.Dispose();
        service.PollPlayback();
        Assert.True(opened[1].Disposed);
        Assert.False(service.Play());
    }

    [Fact]
    public void DisposedPlayerCannotChangePreferencesOrRestart()
    {
        var config = new MandoCodeConfig();
        using var service = new MusicPlayerService(config, [Track("a.mp3")], path => new FakePlayback(path));
        Assert.True(service.Play());
        service.SetVolume(0.25f);
        service.Dispose();

        service.SetVolume(0.75f);
        Assert.Equal(0.25f, config.Music.Volume);
        Assert.False(service.NextTrack());
        Assert.False(service.IsPlaying);
        Assert.False(service.IsPaused);
        Assert.Null(service.CurrentTrack);
    }

    private sealed class FakePlayback(string path) : ITrackPlayback
    {
        public string Path => path;
        public bool Ended { get; set; }
        public bool HasEnded => Ended;
        public bool Disposed { get; private set; }
        public bool Playing { get; private set; }
        public float Volume { get; private set; }
        public void Play() => Playing = true;
        public void Resume() => Playing = true;
        public void Pause() => Playing = false;
        public void SetVolume(float volume) => Volume = volume;
        public void Dispose() => Disposed = true;
    }
}
