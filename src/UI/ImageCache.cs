using System.Windows.Media;

namespace DynamicIsland;

// UI-thread cache. Store small pictures only, never controls or subscribers.
internal sealed class ImageCache<TKey, TImage>(int capacity)
    where TKey : notnull where TImage : ImageSource
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TImage Image)>> _images = new();
    readonly LinkedList<(TKey Key, TImage Image)> _recent = new();

    internal TImage? Get(TKey key)
    {
        if (!_images.TryGetValue(key, out var node)) return null;
        _recent.Remove(node);
        _recent.AddLast(node);
        return node.Value.Image;
    }

    internal void Remember(TKey key, TImage image)
    {
        if (_images.Remove(key, out var previous)) _recent.Remove(previous);
        _images[key] = _recent.AddLast((key, image));
        if (_images.Count <= capacity) return;
        _images.Remove(_recent.First!.Value.Key);
        _recent.RemoveFirst();
    }

    internal void Forget(TKey key, TImage image)
    {
        // Ignore a late failure of an evicted request for the same URL.
        if (!_images.TryGetValue(key, out var cached) || cached.Value.Image != image) return;
        _images.Remove(key);
        _recent.Remove(cached);
    }
}
