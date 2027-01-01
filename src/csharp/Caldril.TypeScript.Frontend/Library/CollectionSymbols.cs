using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Library;

// Profile §6 and §7 Q4. Resolve the library declarations for Map, Set, and
// Symbol (including its iterator key), and the weak collections.
// A user declaration with the same spelling stays distinct.
//
// Read once per process from the shared ProfileLibrary; a library without these declarations
// is a build defect and throws.
internal sealed class CollectionSymbols
{
    private static readonly Lazy<CollectionSymbols> Shared = ProfileLibrary.SharedTable(static () => new CollectionSymbols(ProfileLibrary.Instance));

    private readonly SourceFile file;

    private CollectionSymbols(ProfileLibrary library)
    {
        file = library.File;
        Map = Global("Map");
        ReadonlyMap = Global("ReadonlyMap");
        ReadonlySet = Global("ReadonlySet");
        Set = Global("Set");
        MapConstructor = Global("MapConstructor");
        SetConstructor = Global("SetConstructor");
        Symbol = Global("Symbol");
        WeakMap = Global("WeakMap");
        WeakSet = Global("WeakSet");
    }

    public static CollectionSymbols Instance => Shared.Value;

    // `interface Map<K, V>` and `declare var Map: MapConstructor`, merged: the members of a Map,
    // and the constructor `new Map(...)` names. Set likewise.
    public Symbol Map { get; }

    public Symbol Set { get; }

    internal Symbol ReadonlyMap { get; }

    internal Symbol ReadonlySet { get; }

    public Symbol? RuntimeClass(Symbol? type) =>
        type == Map || type == ReadonlyMap ? Map : type == Set || type == ReadonlySet ? Set :
        type == WeakMap || type == WeakSet ? type : null;

    public Symbol MapConstructor { get; }

    public Symbol SetConstructor { get; }

    // `declare var Symbol: SymbolConstructor`.
    public Symbol Symbol { get; }

    public Symbol WeakMap { get; }

    public Symbol WeakSet { get; }

    private Symbol Global(string name) =>
        file.Locals()?.Get(name) ?? throw new InvalidOperationException($"The new TypeScript compiler's library {ProfileLibrary.FileName} is broken: it declares no '{name}'.");
}
