using System.Globalization;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // A tuple with a thousand elements often needs only its length. Its numbered properties
    // come first, in index order. Reserve their ids in that order for CompareSymbols.
    private int ReserveTupleElements(int count)
    {
        SymbolCount += count;
        return Symbol.ReserveIds(count);
    }

    private sealed class TupleMembers(TupleType tuple, MemberTable named, int first,
        TupleMembers? target = null, TypeMapper? mapper = null) : SymbolTable, IReadOnlyList<Symbol>
    {
        private Symbol?[]? elements;
        internal MemberTable Named => named;

        internal TupleMembers ForReference(Checker checker, MemberTable members, TypeMapper? mapping) =>
            new(tuple, members, mapping is null ? first : checker.ReserveTupleElements(tuple.FixedLength), this, mapping);

        public override int Count => tuple.FixedLength + named.Count;

        public Symbol this[int index] => index < tuple.FixedLength
            ? (elements ??= new Symbol?[tuple.FixedLength])[index] ??= Element(index)
            : named[index - tuple.FixedLength];

        private Symbol Element(int index)
        {
            var flags = tuple.Readonly ? CheckFlags.Readonly : CheckFlags.None;
            if (target is not null)
            {
                var source = target[index];
                if (mapper is null) return source;
                return new TransientSymbol(source.Flags, source.Name, first + index)
                {
                    CheckFlags = flags | CheckFlags.Instantiated,
                    Target = source,
                    Mapper = mapper,
                };
            }
            var optional = (tuple.ElementInfos[index].Flags & ElementFlags.Optional) != 0;
            return new TransientSymbol(SymbolFlags.Property | (optional ? SymbolFlags.Optional : 0), index.ToString(CultureInfo.InvariantCulture), first + index)
            {
                CheckFlags = flags,
                ResolvedType = tuple.AllTypeParameters![index],
            };
        }

        private int Index(string name) =>
            name.Length != 0 && (name[0] != '0' || name.Length == 1) && !name.AsSpan().ContainsAnyExceptInRange('0', '9') &&
            int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < tuple.FixedLength ? index : -1;

        public override Symbol? Get(string name) => Index(name) is >= 0 and var index ? this[index] : named.Get(name);

        public override void Set(string name, Symbol symbol)
        {
            if (Index(name) is >= 0 and var index)
                (elements ??= new Symbol?[tuple.FixedLength])[index] = symbol;
            else
                named.Set(name, symbol);
        }

        public override IEnumerable<KeyValuePair<string, Symbol>> All()
        {
            for (var i = 0; i < tuple.FixedLength; i++)
                yield return new(i.ToString(CultureInfo.InvariantCulture), this[i]);
            foreach (var pair in named.All()) yield return pair;
        }

        public IEnumerator<Symbol> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
