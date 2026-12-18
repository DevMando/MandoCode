using MandoCode.Models;

namespace MandoCode.Services;

/// <summary>
/// Core audio engine for lofi/synthwave background music playback.
/// Uses the platform audio backend; a completed track advances the playlist.
/// </summary>
public class MusicPlayerService : IDisposable
{
    private readonly MandoCodeConfig _config;
    private readonly System.Reflection.Assembly _assembly;
    private readonly string _userMusicPath;
    private readonly Random _random = new();
    private readonly object _lock = new();

    private readonly Func<string, ITrackPlayback> _openPlayback;
    private readonly Action _savePreferences;
    private readonly Timer? _pollTimer;
    private ITrackPlayback? _playback;
    private string? _temporaryTrack;
    private readonly List<MusicTrackInfo> _tracks = new();
    private bool _disposed;

    public bool IsPlaying { get; private set; }
    public bool IsPaused { get; private set; }
    public MusicTrackInfo? CurrentTrack { get; private set; }
    public float Volume => _config.Music.Volume;
    public string Genre => _config.Music.Genre;
    public bool AudioAvailable { get; private set; } = true;
    public string? AudioError { get; private set; }

    public string UserMusicPath => _userMusicPath;

    public MusicPlayerService(MandoCodeConfig config)
    {
        _config = config;
        _openPlayback = TrackPlayback.Open;
        _savePreferences = () => config.Save();
        _pollTimer = new Timer(_ => PollPlayback());
        _assembly = typeof(MusicPlayerService).Assembly;
        _userMusicPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".mandocode", "music");

        EnsureUserMusicFolders();
        DiscoverTracks();
    }

    // Test seam: exercise the playlist without audio hardware or writing user preferences.
    internal MusicPlayerService(MandoCodeConfig config, IEnumerable<MusicTrackInfo> tracks,
        Func<string, ITrackPlayback> openPlayback)
    {
        _config = config;
        _assembly = typeof(MusicPlayerService).Assembly;
        _userMusicPath = "";
        _openPlayback = openPlayback;
        _savePreferences = () => { };
        _tracks.AddRange(tracks);
    }

    /// <summary>
    /// Creates ~/.mandocode/music/lofi/ and ~/.mandocode/music/synthwave/ if they don't exist.
    /// </summary>
    private void EnsureUserMusicFolders()
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_userMusicPath, "lofi"));
            Directory.CreateDirectory(Path.Combine(_userMusicPath, "synthwave"));
        }
        catch { /* non-critical */ }
    }

    /// <summary>
    /// Discovers MP3 tracks from embedded resources and the user's ~/.mandocode/music/ folder.
    /// Embedded resource names follow: {RootNamespace}.Audio.{genre}.{filename}.mp3
    /// User tracks follow: ~/.mandocode/music/{genre}/{filename}.mp3
    /// </summary>
    private void DiscoverTracks()
    {
        _tracks.Clear();

        // 1. Embedded resources (bundled defaults)
        var prefix = "MandoCode.Audio.";
        foreach (var resourceName in _assembly.GetManifestResourceNames())
        {
            if (!resourceName.StartsWith(prefix) || !resourceName.EndsWith(".mp3"))
                continue;

            var afterPrefix = resourceName[prefix.Length..];
            var firstDot = afterPrefix.IndexOf('.');
            if (firstDot < 0) continue;

            var genre = afterPrefix[..firstDot];
            var trackFile = afterPrefix[(firstDot + 1)..];
            var trackName = Path.GetFileNameWithoutExtension(trackFile).Replace('_', ' ');

            _tracks.Add(new MusicTrackInfo
            {
                Name = trackName,
                Genre = genre,
                FileName = trackFile,
                ResourceName = resourceName
            });
        }

        // 2. User's custom tracks from ~/.mandocode/music/{genre}/*.mp3
        if (Directory.Exists(_userMusicPath))
        {
            foreach (var genreDir in Directory.GetDirectories(_userMusicPath))
            {
                var genre = Path.GetFileName(genreDir).ToLowerInvariant();
                foreach (var mp3 in Directory.GetFiles(genreDir, "*.mp3", SearchOption.TopDirectoryOnly))
                {
                    _tracks.Add(new MusicTrackInfo
                    {
                        Name = Path.GetFileNameWithoutExtension(mp3),
                        Genre = genre,
                        FileName = Path.GetFileName(mp3),
                        FilePath = mp3
                    });
                }
            }
        }
    }

    /// <summary>
    /// Gets distinct genre names from all discovered tracks.
    /// </summary>
    public List<string> GetAvailableGenres()
    {
        return _tracks
            .Select(t => t.Genre)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g)
            .ToList();
    }

    /// <summary>
    /// Gets all available tracks, optionally filtered by genre.
    /// </summary>
    public List<MusicTrackInfo> GetAvailableTracks(string? genre = null)
    {
        if (string.IsNullOrEmpty(genre))
            return _tracks.ToList();

        return _tracks.Where(t => t.Genre.Equals(genre, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// Starts playing a random track from the specified genre (or current preference).
    /// </summary>
    public bool Play(string? genre = null)
    {
        lock (_lock)
        {
            if (_disposed) return false;
            genre ??= _config.Music.Genre;
            _config.Music.Genre = genre;

            var genreTracks = GetAvailableTracks(genre);
            if (genreTracks.Count == 0)
            {
                // Try fallback to any genre
                genreTracks = _tracks.ToList();
                if (genreTracks.Count == 0)
                {
                    AudioError = $"No MP3 files found. Drop .mp3 files into ~/.mandocode/music/{{genre}}/ (e.g. {_userMusicPath}/lofi/)";
                    return false;
                }
            }

            // Pick a random track (avoid repeating current if possible)
            MusicTrackInfo track;
            if (genreTracks.Count > 1 && CurrentTrack != null)
            {
                var candidates = genreTracks.Where(t => t != CurrentTrack).ToList();
                track = candidates[_random.Next(candidates.Count)];
            }
            else
            {
                track = genreTracks[_random.Next(genreTracks.Count)];
            }

            return PlayTrack(track);
        }
    }

    /// <summary>
    /// Plays a specific track and queues the next on completion. Supports both embedded resources and local files.
    /// </summary>
    private bool PlayTrack(MusicTrackInfo track)
    {
        lock (_lock)
        {
            // Stop any current playback
            StopInternal();

            try
            {
                string path = track.FilePath;
                if (string.IsNullOrEmpty(path))
                {
                    using var stream = _assembly.GetManifestResourceStream(track.ResourceName)
                        ?? throw new FileNotFoundException($"Embedded audio resource not found: {track.ResourceName}");

                    // The OS decoder accepts a file path; own and remove the temporary copy.
                    _temporaryTrack = Path.Combine(Path.GetTempPath(), $"mandocode-{Guid.NewGuid():N}.mp3");
                    using var file = new FileStream(_temporaryTrack, FileMode.CreateNew, FileAccess.Write);
                    stream.CopyTo(file);
                    path = _temporaryTrack;
                }

                _playback = _openPlayback(path);
                _playback.SetVolume(_config.Music.Volume);
                _playback.Play();

                CurrentTrack = track;
                IsPlaying = true;
                IsPaused = false;
                AudioAvailable = true;
                AudioError = null;
                _pollTimer?.Change(500, 500);
                return true;
            }
            catch (Exception ex)
            {
                PlaybackFailed(ex);
                return false;
            }
        }
    }

    /// <summary>
    /// Stops playback.
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            if (_disposed) return;
            StopInternal();
            IsPlaying = false;
            IsPaused = false;
            CurrentTrack = null;
        }
        SavePreferences();
    }

    private void StopInternal()
    {
        _pollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        try { _playback?.Dispose(); } catch { /* Best effort if a device disappears. */ }
        _playback = null;
        if (_temporaryTrack != null)
        {
            try { File.Delete(_temporaryTrack); } catch { /* Best effort cleanup. */ }
            _temporaryTrack = null;
        }
        IsPlaying = false;
        IsPaused = false;
    }

    private void PlaybackFailed(Exception error)
    {
        StopInternal();
        CurrentTrack = null;
        AudioAvailable = false;
        AudioError = $"Audio playback failed: {error.Message}";
    }

    /// <summary>Toggles pause/resume without restarting the track.</summary>
    public void TogglePause()
    {
        lock (_lock)
        {
            if (_disposed || _playback == null) return;
            try
            {
                if (IsPaused)
                {
                    _playback.Resume();
                    IsPaused = false;
                    IsPlaying = true;
                }
                else
                {
                    _playback.Pause();
                    IsPaused = true;
                    IsPlaying = false;
                }
            }
            catch (Exception ex) { PlaybackFailed(ex); }
        }
    }

    /// <summary>Checks completion while holding the same lock used by Stop and Next.
    /// A deliberate stop or a stale timer callback cannot resurrect a stopped playlist.</summary>
    internal void PollPlayback()
    {
        lock (_lock)
        {
            if (_disposed || !IsPlaying || IsPaused || _playback == null) return;
            try
            {
                if (_playback.HasEnded)
                    Play(_config.Music.Genre);
            }
            catch (Exception ex) { PlaybackFailed(ex); }
        }
    }

    /// <summary>
    /// Skips to the next random track in the current genre.
    /// </summary>
    public bool NextTrack()
    {
        return Play(_config.Music.Genre);
    }

    /// <summary>
    /// Sets playback volume (0.0 - 1.0).
    /// </summary>
    public void SetVolume(float volume)
    {
        if (!float.IsFinite(volume)) return;
        volume = Math.Clamp(volume, 0f, 1f);
        _config.Music.Volume = volume;

        lock (_lock)
        {
            if (_disposed) return;
            try { _playback?.SetVolume(volume); }
            catch (Exception ex) { PlaybackFailed(ex); }
        }

        SavePreferences();
    }

    /// <summary>
    /// Persists current music preferences to config.
    /// </summary>
    private void SavePreferences()
    {
        try { _savePreferences(); } catch { /* non-critical */ }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            StopInternal();
            _pollTimer?.Dispose();
            CurrentTrack = null;
        }
    }
}
