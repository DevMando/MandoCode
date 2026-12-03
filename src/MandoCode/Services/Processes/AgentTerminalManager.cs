using System.Diagnostics;
using System.Collections.Concurrent;
using System.Text;

namespace MandoCode.Services;

public sealed record AgentTerminalSnapshot(string Id, string SessionId, string Command, string Output,
    bool Truncated, bool Finished, int? ExitCode, string? StopReason, bool Released);

/// <summary>Protocol-independent, session-owned command processes with bounded UTF-8 output.</summary>
public sealed class AgentTerminalManager(IReadOnlyDictionary<string, string> environment,
    Action<AgentTerminalSnapshot>? changed = null, TimeSpan? maxDuration = null) : IAsyncDisposable
{
    private static readonly ConcurrentDictionary<int, Process> Live = new();
    private static int _exitHookInstalled;
    public const int DefaultOutputBytes = 64 * 1024;
    public const int MaxOutputBytes = 1024 * 1024;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = [];
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _dispose;
    private bool _closed;

    private sealed class Entry(string id, string owner, string command, Process process, int limit, CancellationTokenSource lifetime)
    {
        public readonly object Gate = new();
        public string Id = id, Owner = owner, Command = command;
        public Process Process = process;
        public int Limit = limit;
        public byte[] Buffer = new byte[limit];
        public int Start, Length;
        public bool Truncated, Released;
        public volatile bool Finished;
        public int? ExitCode;
        public string? StopReason;
        public long LastPublished;
        public CancellationTokenSource Lifetime = lifetime, StopReading = new();
        public CancellationTokenRegistration Registration;
        public readonly TaskCompletionSource<AgentTerminalSnapshot> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public string Create(string sessionId, string command, IReadOnlyList<string> args, string cwd,
        IReadOnlyDictionary<string, string> extraEnvironment, ulong? outputByteLimit, CancellationToken turn)
    {
        turn.ThrowIfCancellationRequested();
        var duration = maxDuration ?? TimeSpan.FromMinutes(10);
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromDays(1)) throw new ArgumentOutOfRangeException(nameof(maxDuration));
        if (string.IsNullOrWhiteSpace(command) || command.Contains('\0')) throw new ArgumentException("A terminal command is required.");
        var info = new ProcessStartInfo(command)
        {
            WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        info.Environment.Clear();
        foreach (var item in environment.Concat(extraEnvironment))
        {
            if (string.IsNullOrEmpty(item.Key) || item.Key.Contains('=') || item.Key.Contains('\0') || item.Value.Contains('\0'))
                throw new ArgumentException("Invalid terminal environment variable.");
            info.Environment[item.Key] = item.Value;
        }
        Entry entry;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_entries.Count >= 32 || _entries.Values.Count(e => !e.Finished) >= 8)
                throw new InvalidOperationException("Too many terminals in this agent. Release completed terminals before starting more.");
            if (Interlocked.Exchange(ref _exitHookInstalled, 1) == 0)
                AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                {
                    foreach (var child in Live.Values)
                        try { if (!child.HasExited) child.Kill(entireProcessTree: true); } catch { }
                };
            var process = Process.Start(info) ?? throw new IOException("Could not start the terminal command.");
            Live[process.Id] = process;
            try { process.StandardInput.Close(); } catch (IOException) { } // No interactive input operation; fast-exiting commands may already close the pipe.
            var lifetime = CancellationTokenSource.CreateLinkedTokenSource(turn, _shutdown.Token);
            lifetime.CancelAfter(duration);
            var limit = outputByteLimit is { } bytes ? (int)Math.Min(bytes, (ulong)MaxOutputBytes) : DefaultOutputBytes;
            entry = new(Guid.NewGuid().ToString("N"), sessionId, command, process, limit, lifetime);
            _entries.Add(entry.Id, entry);
            entry.Registration = lifetime.Token.Register(() => Stop(entry,
                _shutdown.IsCancellationRequested ? "Agent stopped" : turn.IsCancellationRequested ? "Cancelled" : "Time limit reached"));
        }
        Publish(entry, force: true);
        _ = MonitorAsync(entry);
        return entry.Id;
    }

    public AgentTerminalSnapshot Output(string sessionId, string id) => Snapshot(Find(sessionId, id));
    public Task<AgentTerminalSnapshot> WaitAsync(string sessionId, string id, CancellationToken cancellation) =>
        Find(sessionId, id).Done.Task.WaitAsync(cancellation);
    public async Task KillAsync(string sessionId, string id, CancellationToken cancellation)
    {
        var entry = Find(sessionId, id);
        Stop(entry, "Stopped");
        await entry.Done.Task.WaitAsync(cancellation);
    }
    public async Task ReleaseAsync(string sessionId, string id, CancellationToken cancellation)
    {
        Entry entry;
        lock (_gate) { entry = Find(sessionId, id); _entries.Remove(id); }
        lock (entry.Gate) entry.Released = true;
        Stop(entry, "Released");
        // Finish cleanup even if the requesting RPC is cancelled after release starts.
        await entry.Done.Task;
        Publish(entry, force: true);
        entry.Process.Dispose();
        entry.StopReading.Dispose();
        cancellation.ThrowIfCancellationRequested();
    }
    public async Task StopSessionAsync(string sessionId, bool release)
    {
        Entry[] entries;
        lock (_gate) entries = _entries.Values.Where(e => e.Owner == sessionId).ToArray();
        foreach (var entry in entries)
        {
            if (release)
            {
                try { await ReleaseAsync(sessionId, entry.Id, CancellationToken.None); }
                catch (KeyNotFoundException) { }
            }
            else Stop(entry, "Cancelled");
        }
        if (!release) await Task.WhenAll(entries.Select(e => e.Done.Task));
    }
    private Entry Find(string owner, string id)
    {
        lock (_gate)
        {
            if (string.IsNullOrEmpty(id) || !_entries.TryGetValue(id, out var entry) || entry.Owner != owner)
                throw new KeyNotFoundException("No terminal with that ID belongs to this ACP session.");
            return entry;
        }
    }
    private static AgentTerminalSnapshot Snapshot(Entry entry, int? maxBytes = null)
    {
        lock (entry.Gate)
        {
            var length = Math.Min(entry.Length, maxBytes ?? entry.Length);
            var start = entry.Limit == 0 ? 0 : (entry.Start + entry.Length - length) % entry.Limit;
            while (length > 0 && (entry.Buffer[start] & 0xC0) == 0x80) { start = (start + 1) % entry.Limit; length--; }
            var bytes = new byte[length];
            var first = Math.Min(length, entry.Limit - start);
            entry.Buffer.AsSpan(start, first).CopyTo(bytes);
            entry.Buffer.AsSpan(0, length - first).CopyTo(bytes.AsSpan(first));
            return new(entry.Id, entry.Owner, entry.Command, Encoding.UTF8.GetString(bytes), entry.Truncated || length < entry.Length,
                entry.Finished, entry.ExitCode, entry.StopReason, entry.Released);
        }
    }
    private void Publish(Entry entry, bool force = false)
    {
        lock (entry.Gate)
        {
            if (!force && Stopwatch.GetElapsedTime(entry.LastPublished) < TimeSpan.FromMilliseconds(50)) return;
            entry.LastPublished = Stopwatch.GetTimestamp();
        }
        try { changed?.Invoke(Snapshot(entry, 32 * 1024)); }
        catch (Exception ex) { Debug.WriteLine("Terminal display update failed: " + ex.Message); }
    }
    private void Stop(Entry entry, string reason)
    {
        lock (entry.Gate)
        {
            if (entry.Finished) return;
            entry.StopReason ??= reason;
            try { if (!entry.Process.HasExited) entry.Process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }
    private async Task PumpAsync(Entry entry, StreamReader reader)
    {
        var buffer = new char[4096];
        var carry = "";
        try
        {
            while (true)
            {
                var count = await reader.ReadAsync(buffer.AsMemory(), entry.StopReading.Token);
                if (count == 0) break;
                var text = carry + new string(buffer, 0, count);
                carry = text.Length > 0 && char.IsHighSurrogate(text[^1]) ? text[^1..] : "";
                if (carry.Length > 0) text = text[..^1];
                Append(entry, text);
            }
            if (carry.Length > 0) Append(entry, "\uFFFD");
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }
    }
    private void Append(Entry entry, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        lock (entry.Gate)
        {
            if (bytes.Length > 0 && entry.Limit == 0) entry.Truncated = true;
            else if (bytes.Length >= entry.Limit && bytes.Length > 0)
            {
                var start = bytes.Length - entry.Limit;
                while (start < bytes.Length && (bytes[start] & 0xC0) == 0x80) start++;
                entry.Truncated |= entry.Length > 0 || start > 0;
                entry.Start = 0;
                entry.Length = bytes.Length - start;
                bytes.AsSpan(start).CopyTo(entry.Buffer);
            }
            else if (bytes.Length > 0)
            {
                var drop = Math.Max(0, entry.Length + bytes.Length - entry.Limit);
                if (drop > 0)
                {
                    entry.Truncated = true;
                    entry.Start = (entry.Start + drop) % entry.Limit;
                    entry.Length -= drop;
                    while (entry.Length > 0 && (entry.Buffer[entry.Start] & 0xC0) == 0x80)
                    { entry.Start = (entry.Start + 1) % entry.Limit; entry.Length--; }
                }
                var position = (entry.Start + entry.Length) % entry.Limit;
                var first = Math.Min(bytes.Length, entry.Limit - position);
                bytes.AsSpan(0, first).CopyTo(entry.Buffer.AsSpan(position));
                bytes.AsSpan(first).CopyTo(entry.Buffer);
                entry.Length += bytes.Length;
            }
        }
        Publish(entry);
    }
    private async Task MonitorAsync(Entry entry)
    {
        var stdout = PumpAsync(entry, entry.Process.StandardOutput);
        var stderr = PumpAsync(entry, entry.Process.StandardError);
        try
        {
            await entry.Process.WaitForExitAsync();
            try { await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (TimeoutException) { entry.StopReading.Cancel(); await Task.WhenAll(stdout, stderr); }
            lock (entry.Gate) entry.ExitCode = entry.Process.ExitCode;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        { lock (entry.Gate) entry.StopReason ??= "Process unavailable"; }
        finally
        {
            Live.TryRemove(entry.Process.Id, out _);
            entry.Registration.Dispose();
            entry.Lifetime.Dispose();
            lock (entry.Gate) entry.Finished = true;
            Publish(entry, force: true);
            entry.Done.TrySetResult(Snapshot(entry));
        }
    }
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            _closed = true;
            return new(_dispose ??= DisposeCoreAsync());
        }
    }
    private async Task DisposeCoreAsync()
    {
        Entry[] entries;
        lock (_gate) { entries = _entries.Values.ToArray(); _entries.Clear(); }
        await _shutdown.CancelAsync();
        foreach (var entry in entries) Stop(entry, "Agent stopped");
        await Task.WhenAll(entries.Select(e => e.Done.Task));
        foreach (var entry in entries) { entry.Process.Dispose(); entry.StopReading.Dispose(); }
        _shutdown.Dispose();
    }
}
