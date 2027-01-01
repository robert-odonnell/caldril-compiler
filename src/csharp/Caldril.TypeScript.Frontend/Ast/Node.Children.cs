using System.Collections;

namespace Caldril.TypeScript.Frontend.Ast;

internal partial class Node
{
    // A token holds its text here. Most other nodes have only one or two children.
    // Give a list with room to grow only to nodes with more than four children.
    private object? content;

    public ChildList Children => new(this);

    // Every child in source order, as in ForEachChild.
    internal readonly struct ChildList(Node owner) : IReadOnlyList<Node>
    {
        public int Count => owner.content switch
        {
            Layout layout => layout.Count,
            Node => 1,
            Node[] few => few.Length,
            List<Node> many => many.Count,
            _ => 0,
        };

        public Node this[int index]
        {
            get => owner.content switch
            {
                Layout layout => owner.PackedChild(layout, index),
                Node single when index == 0 => single,
                Node[] few => few[index],
                List<Node> many => many[index],
                _ => throw new ArgumentOutOfRangeException(nameof(index)),
            };
            set
            {
                owner.Unpack();
                switch (owner.content)
                {
                    case Node when index == 0: owner.content = value; break;
                    case Node[] few: few[index] = value; break;
                    case List<Node> many: many[index] = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(index));
                }
            }
        }

        public Node? FirstOrDefault() => Count > 0 ? this[0] : null;

        public ReadOnlySpan<Node> AsSpan() => owner.content switch
        {
            Layout => this.ToArray(),
            Node single => new[] { single },
            Node[] few => few,
            List<Node> many => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(many),
            _ => [],
        };

        public void Add(Node child) => Insert(Count, child);

        public void AddRange(IEnumerable<Node> children)
        {
            foreach (var child in children) Add(child);
        }

        public void Insert(int index, Node child)
        {
            owner.Unpack();
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)Count);
            switch (owner.content)
            {
                case Node single:
                    owner.content = index == 0 ? new[] { child, single } : new[] { single, child };
                    break;
                case Node[] few when few.Length < 4:
                    var grown = new Node[few.Length + 1];
                    Array.Copy(few, grown, index);
                    grown[index] = child;
                    Array.Copy(few, index, grown, index + 1, few.Length - index);
                    owner.content = grown;
                    break;
                case Node[] few:
                    var list = new List<Node>(8);
                    list.AddRange(few);
                    list.Insert(index, child);
                    owner.content = list;
                    break;
                case List<Node> many:
                    many.Insert(index, child);
                    break;
                default:
                    if (owner.content is string { Length: > 0 } text) owner.Set(Extra.Text, text);
                    owner.content = child;
                    break;
            }
        }

        public void InsertRange(int index, IEnumerable<Node> children)
        {
            foreach (var child in children) Insert(index++, child);
        }

        public void RemoveAt(int index)
        {
            owner.Unpack();
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count);
            switch (owner.content)
            {
                case Node: Clear(); break;
                case Node[] few when few.Length == 2: owner.content = few[1 - index]; break;
                case Node[] few:
                    var smaller = new Node[few.Length - 1];
                    Array.Copy(few, smaller, index);
                    Array.Copy(few, index + 1, smaller, index, smaller.Length - index);
                    owner.content = smaller;
                    break;
                case List<Node> many: many.RemoveAt(index); break;
            }
        }

        public bool Remove(Node child)
        {
            var index = IndexOf(child);
            if (index >= 0) RemoveAt(index);
            return index >= 0;
        }

        public void Clear()
        {
            owner.Unpack();
            if (owner.content is not string)
            {
                owner.content = owner.Get<string>(Extra.Text);
                owner.Set(Extra.Text, null);
            }
        }

        public int IndexOf(Node child)
        {
            for (var i = 0; i < Count; i++)
                if (this[i] == child) return i;
            return -1;
        }

        public int FindIndex(Predicate<Node> isWanted)
        {
            for (var i = 0; i < Count; i++)
                if (isWanted(this[i])) return i;
            return -1;
        }

        public bool Exists(Predicate<Node> isWanted) => FindIndex(isWanted) >= 0;

        public bool Contains(Node child) => IndexOf(child) >= 0;

        public Enumerator GetEnumerator() => new(this);
        IEnumerator<Node> IEnumerable<Node>.GetEnumerator() => Each(this);
        IEnumerator IEnumerable.GetEnumerator() => Each(this);

        private static IEnumerator<Node> Each(ChildList children)
        {
            for (var i = 0; i < children.Count; i++) yield return children[i];
        }

        internal struct Enumerator(ChildList children)
        {
            private int index = -1;
            public readonly Node Current => children[index];
            public bool MoveNext() => ++index < children.Count;
        }
    }
}
