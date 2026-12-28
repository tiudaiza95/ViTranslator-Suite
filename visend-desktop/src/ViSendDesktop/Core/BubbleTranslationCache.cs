using System.Security.Cryptography;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.Core;

// Only used on the UI dispatcher. Never retain a screenshot or a previous screen position.
public sealed class BubbleTranslationCache
{
    private const int Capacity = 1500;
    private const long LifetimeMs = 30 * 60 * 1000;
    internal readonly record struct Key(string Process, bool Right, int Width, int Height, Guid Pixels);
    private sealed record Entry(Key Key, ulong Header, string Original, string Vietnamese, bool Button, long Time);
    private readonly LinkedList<Entry> _recent = new();
    private readonly Dictionary<Key, LinkedListNode<Entry>> _lookup = new();

    private void RemoveOldest()
    {
        _lookup.Remove(_recent.First!.Value.Key);
        _recent.RemoveFirst();
    }

    public void Clear()
    {
        _recent.Clear();
        _lookup.Clear();
    }

    public sealed class Batch
    {
        internal readonly List<(int Index, Key Key)> Requests = new();
        public List<DetectedBubbleBand> Missing { get; } = new();
        public List<OverlayBubbleItem> Restored { get; } = new();
        public bool Complete => Missing.Count == 0;
        internal ulong Header { get; init; }

        // The image is numbered densely over missing bands only. Map back before snapping.
        public void Merge(ScreenOverlayResult result)
        {
            foreach (var item in result.Items)
                if (item.BandIndex >= 0)
                    item.BandIndex = Requests[item.BandIndex].Index;
            result.SkippedIds = result.SkippedIds
                .Where(id => (uint)id < Requests.Count)
                .Select(id => Requests[id].Index).ToHashSet();
            result.Items.AddRange(Restored);
        }
    }

    public Batch Prepare(string process, ulong header, List<DetectedBubbleBand> bands,
        byte[] pixels, int width, int stride, bool refresh = false, long? nowMs = null)
    {
        long now = nowMs ?? Environment.TickCount64;
        while (_recent.First != null && now - _recent.First.Value.Time >= LifetimeMs)
            RemoveOldest();

        var batch = new Batch { Header = header };
        string app = process.ToUpperInvariant();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> digest = stackalloc byte[32];
        for (int i = 0; i < bands.Count; i++)
        {
            var b = bands[i];
            // Ignore rounded corners at the outer edges. Include the entire text area,
            // including punctuation, numbers and the original line wrapping.
            for (int y = b.Y0 + 1; y < b.Y1 - 1; y++)
            {
                int inset = Math.Min(y - b.Y0, b.Y1 - y) < 6 ? 6 : 2;
                hash.AppendData(pixels.AsSpan(y * stride + (b.X0 + inset) * 3, (b.Width - 2 * inset) * 3));
            }
            hash.GetHashAndReset(digest);
            var key = new Key(app, b.X0 + b.X1 > width, b.Width, b.Height, new Guid(digest[..16]));
            if (!refresh && header != 0 && _lookup.TryGetValue(key, out var node) &&
                ScreenChatCapture.HammingDistance(node.Value.Header, header) <= 5)
            {
                var hit = node.Value;
                _recent.Remove(node);
                node.Value = hit with { Time = now };
                _recent.AddLast(node);
                if (hit.Vietnamese.Length != 0)
                    batch.Restored.Add(new OverlayBubbleItem
                    {
                        BandIndex = i, OriginalText = hit.Original, TranslatedVi = hit.Vietnamese, IsButton = hit.Button
                    });
                continue;
            }
            batch.Missing.Add(b);
            batch.Requests.Add((i, key));
        }
        return batch;
    }

    public void Record(Batch batch, ScreenOverlayResult result, long? nowMs = null)
    {
        if (!result.Ok || batch.Header == 0) return;
        long now = nowMs ?? Environment.TickCount64;
        foreach (var (index, key) in batch.Requests)
        {
            var item = result.Items.FirstOrDefault(x => x.BandIndex == index);
            // An omitted ID may be a model error. Only remember explicit skips.
            if (item == null && !result.SkippedIds.Contains(index)) continue;
            if (item != null && string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;
            if (_lookup.Remove(key, out var old)) _recent.Remove(old);
            _lookup[key] = _recent.AddLast(new Entry(key, batch.Header, item?.OriginalText ?? "",
                item?.TranslatedVi ?? "", item?.IsButton ?? false, now));
            if (_lookup.Count > Capacity) RemoveOldest();
        }
    }
}
