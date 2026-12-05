using System.Collections.Concurrent;
using Spectre.Console.Rendering;

namespace MandoCode.Services;

/// <summary>Current frames only, independent of agent transcripts. Components remove their frame on disposal.</summary>
public sealed class AnimationFrameStore
{
    private readonly ConcurrentDictionary<string, IRenderable> _frames = new(StringComparer.Ordinal);
    public void Set(string id, IRenderable frame) => _frames[id] = frame;
    public IRenderable? Find(string id) => _frames.GetValueOrDefault(id);
    public void Remove(string id) => _frames.TryRemove(id, out _);
}
