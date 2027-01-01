using System.Collections;

namespace Caldril.Hil;

// What an operation uses, in order. The compiler asks for this of every operation of every library in each
// compilation, so a loop over it, or over one kind of it, allocates nothing and keeps no copy of a part.
public readonly struct UseList(IReadOnlyList<Operand> operands, IReadOnlyList<Part> parts, Operand? called, Operand? held) : IEnumerable<Operand>
{
    public Enumerator GetEnumerator() => new(operands, parts, called, held);
    IEnumerator<Operand> IEnumerable<Operand>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public Only<T> OfType<T>() where T : Operand => new(this);

    public struct Enumerator(IReadOnlyList<Operand> operands, IReadOnlyList<Part> parts, Operand? called, Operand? held) : IEnumerator<Operand>
    {
        private readonly int operandCount = operands.Count, partCount = parts.Count;
        private int operand, part, last;
        // The value of a part whose key was given first.
        private Operand? value;
        private Operand current = null!;

        public readonly Operand Current => current;
        readonly object IEnumerator.Current => current;

        public bool MoveNext()
        {
            if (operand < operandCount) { current = operands[operand++]; return true; }
            if (value is { } waiting) { current = waiting; value = null; return true; }
            if (part < partCount)
            {
                var next = parts[part++];
                if (next.Key is { } key) { current = key; value = next.Value; }
                else current = next.Value;
                return true;
            }
            if (last == 0) { last = 1; if (called != null) { current = called; return true; } }
            if (last == 1) { last = 2; if (held != null) { current = held; return true; } }
            return false;
        }

        public void Reset() => throw new NotSupportedException();
        public readonly void Dispose() { }
    }

    public readonly struct Only<T>(UseList all) : IEnumerable<T> where T : Operand
    {
        public Enumerator GetEnumerator() => new(all.GetEnumerator());
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator(UseList.Enumerator all) : IEnumerator<T>
        {
            private UseList.Enumerator all = all;
            private T current = null!;

            public readonly T Current => current;
            readonly object IEnumerator.Current => current;

            public bool MoveNext()
            {
                while (all.MoveNext())
                    if (all.Current is T found) { current = found; return true; }
                return false;
            }

            public void Reset() => throw new NotSupportedException();
            public readonly void Dispose() { }
        }
    }
}
