using System;
using System.Collections.Generic;
using Xui.Core.Canvas;

namespace Xui.Runtime.Software.Font;

/// <summary>Reusable CPU text resources for a font catalog. Keys identify the actual parsed face.</summary>
public sealed class SoftwareTextCache
{
    private readonly Lru<(TrueTypeFont, string, nfloat, TextAlign), TextLayout> runs = new(64 * 1024);
    private readonly Lru<(TrueTypeFont, int, double, int, int), GlyphMask?> masks = new(4 * 1024 * 1024);
    public long GlyphMisses { get; private set; }
    public long LayoutMisses { get; private set; }

    internal TextLayout Layout(TrueTypeFont face, string text, nfloat size, TextAlign align = TextAlign.Left)
    {
        if (align == TextAlign.Start) align = TextAlign.Left;
        var key = (face, text, size, align);
        lock (runs)
        {
            if (runs.TryGet(key, out var layout)) return layout;
            LayoutMisses++;
            layout = new TextLayout(face, text, size, align);
            runs.Store(key, layout, 32L + text.Length + layout.Glyphs.Count);
            return layout;
        }
    }

    internal GlyphMask? Mask(TrueTypeFont face, int id, double size, int x, int y)
    {
        var key = (face, id, size, x, y);
        lock (masks)
        {
            if (masks.TryGet(key, out var mask)) return mask;
            GlyphMisses++;
            mask = GlyphMask.Create(face, id, size, x, y);
            masks.Store(key, mask, 128 + (mask?.Coverage.Length ?? 0));
            return mask;
        }
    }

    private sealed class Lru<K, V>(int budget) where K : notnull
    {
        private readonly LinkedList<(K Key, V Value, int Cost)> order = new();
        private readonly Dictionary<K, LinkedListNode<(K Key, V Value, int Cost)>> index = new();
        private int total;

        public bool TryGet(K key, out V value)
        {
            if (index.TryGetValue(key, out var node))
            {
                order.Remove(node);
                order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
            value = default!;
            return false;
        }

        public void Store(K key, V value, long cost)
        {
            if (cost > budget) return;
            while (total + cost > budget)
            {
                var last = order.Last!;
                order.RemoveLast();
                index.Remove(last.Value.Key);
                total -= last.Value.Cost;
            }
            index.Add(key, order.AddFirst((key, value, (int)cost)));
            total += (int)cost;
        }
    }
}
