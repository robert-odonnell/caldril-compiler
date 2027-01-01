using System.Numerics;

namespace Caldril.TypeScript.Frontend.Ast;

internal partial class Node
{
    // Bound nodes with the same slots can share their layout. In a.b for instance
    // both children are already in slots, in the order expression, name.
    private sealed record Layout(ulong Mask, int Count, int[]? Order);

    private int PackedStart => (int)maskOrStart;
    private ulong Mask => content is Layout layout ? layout.Mask : maskOrStart;

    private Node PackedChild(Layout layout, int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)layout.Count);
        var at = layout.Order is { } order ? order[index] : index - layout.Count;
        return (Node)((object?[])slots!)[PackedStart + at]!;
    }

    // During construction every node has its own arrays. Once bound, keep the
    // references in blocks, with any separate children just before the slots.
    internal sealed class BoundNodes
    {
        private readonly Dictionary<(ulong Mask, int Count), Layout> layouts = [];
        private object?[] block = [];
        private int next;

        internal void Pack(Node node)
        {
            if (node.content is Layout) return;
            RuntimeHelpers.EnsureSufficientExecutionStack();
            var children = node.Children;
            foreach (var child in children) Pack(child);
            if (node.content is string || node.slots is not object?[] && children.Count < 2) return;

            var count = children.Count;
            var size = BitOperations.PopCount(node.Mask) + BitOperations.PopCount(node.extra);
            var layout = Shape(node, count, size);
            var needed = size + (layout.Order is null ? count : 0);
            if (needed > block.Length - next)
            {
                block = new object?[Math.Max(512, needed)];
                next = 0;
            }
            if (layout.Order is null)
                foreach (var child in children) block[next++] = child;
            node.maskOrStart = (uint)next;
            if (node.slots is object?[] array) Array.Copy(array, 0, block, next, size);
            else if (size != 0) block[next] = node.slots;
            next += size;
            node.slots = block;
            node.content = layout;
        }

        private Layout Shape(Node node, int count, int size)
        {
            var key = (node.Mask, count);
            if (!layouts.TryGetValue(key, out var layout))
            {
                int[]? order = null;
                if (count > 0 && count <= size && node.slots is object?[] slots)
                {
                    order = new int[count];
                    for (var i = 0; i < count; i++)
                    {
                        var at = Array.IndexOf(slots, node.Children[i]);
                        if (at < 0) { order = null; break; }
                        order[i] = at;
                    }
                }
                return layouts[key] = new(node.Mask, count, order);
            }
            if (layout.Order is { } previous)
            {
                for (var i = 0; i < count; i++)
                {
                    if (node.slots is object?[] values && previous[i] < size && values[previous[i]] == node.Children[i]) continue;
                    // A slot can be absent from the child list on a recovered tree.
                    var separate = (node.Mask, ~count);
                    return layouts.TryGetValue(separate, out var other) ? other : layouts[separate] = new(node.Mask, count, null);
                }
            }
            return layout;
        }
    }

    // A later edit belongs to this node alone.
    private void Unpack()
    {
        if (content is not Layout layout) return;
        var count = BitOperations.PopCount(layout.Mask) + BitOperations.PopCount(extra);
        var values = (object?[])slots!;
        var start = PackedStart;
        var children = Children.AsSpan();
        slots = count switch { 0 => null, 1 => values[start], _ => values[start..(start + count)] };
        maskOrStart = layout.Mask;
        content = null;
        foreach (var child in children) Children.Add(child);
    }
}
