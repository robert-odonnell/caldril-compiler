using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Projects;

internal sealed partial class NativeTypes
{
    private Symbol? Declared(Symbol? symbol, SymbolFlags meaning = SymbolFlags.Value)
    {
        if (symbol == null || checker.IsUnknownSymbol(symbol)) return null;
        if ((symbol.Flags & SymbolFlags.Alias) != 0)
            symbol = checker.ResolveAliasOf(symbol, meaning);
        if (symbol == null) return null;
        if ((symbol.Flags & SymbolFlags.ExportValue) != 0) symbol = checker.GetExportSymbolOfSymbol(symbol);
        return (symbol.Flags & SymbolFlags.Transient) != 0 && checker.GetRootSymbols(symbol) is [var root] ? root : symbol;
    }

    internal Symbol? GetSymbolAtLocation(Node node) => Declared(checker.NavigationSymbol(node), Checker.MeaningAt(node));
    internal Symbol GlobalThis => checker.GlobalThisSymbol;
    internal bool ObjectDomain(CheckerType type) => (type.Flags & TypeFlags.NonPrimitive) != 0 ||
        (type.Flags & TypeFlags.Object) != 0 && NativeOf(type) == null && checker.IsEmptyObjectType(type);
    internal Symbol? GetShorthandValueSymbol(Node name) => Declared(checker.GetResolvedSymbol(name));
    internal CheckerType GetTypeOfExpression(Node expression) => checker.GetTypeAtLocation(expression);
    internal CheckerType? Present(CheckerType type) =>
        checker.GetNonNullableType(type) is var value && (value.Flags & TypeFlags.Never) == 0 ? value : null;
    internal string TypeToString(CheckerType type) => Name(type);
    internal IEnumerable<(string Name, Symbol? Target)> ModuleProperties(Symbol module)
    {
        foreach (var (name, property) in checker.GetExportsOfModuleOf(module).All())
            if (name != InternalSymbolName.ExportStar && (checker.GetSymbolFlags(property) & SymbolFlags.Value) != 0)
                yield return (name, Declared(property));
    }

    internal Symbol? NativeOf(CheckerType? type) => type != null && (type.Flags & TypeFlags.Object) != 0 &&
        NativeInterface.Is(type.Symbol) ? Declared(type.Symbol, SymbolFlags.Type) : null;

    internal Symbol? NativeInterfaceAt(Node heritage) => NativeOf(checker.GetTypeAtLocation(heritage));
    internal Symbol? NativeTypeAt(Node node) => NativeOf(Present(GetTypeOfExpression(node)));
    internal Symbol? Beside(Node node) => Present(GetTypeOfExpression(node)) is { } type && (type.Flags & TypeFlags.Union) != 0
        ? type.Types().Select(NativeOf).FirstOrDefault(symbol => symbol != null) : null;
    internal bool NativeExtends(Symbol source, Symbol target) => source == target || NativeBasesOf(source).Contains(target);

    // spec: CMP-NATIVE-001(1), CMP-NATIVE-004(1). TypeScript's structural
    // check has succeeded. Ask its relater again with nominal handles, at
    // the assignment sites and the exact overload it already selected.
    internal IEnumerable<(Node At, string Why)> RefusedAssignments(Node? call = null)
    {
        foreach (var site in call == null ? checker.AssignmentSites :
            checker.ArgumentSites(call).Concat(checker.ConstraintSites(call).Select(pair => pair.Site)))
        {
            if (site.Source == site.Target || layout.FileOf(site.ErrorNode) == null) continue;
            // Spreading a list or tuple supplies its stored items. Even
            // when written inline, its entries are no longer fresh.
            var source = site.Expression switch
            {
                null => site.Source,
                { Kind: Kind.SpreadElement } => checker.GetRegularTypeOfObjectLiteral(
                    checker.GetElementTypeOfArrayType(GetTypeOfExpression(site.Expression.Expression()!)) ?? site.Source),
                { Kind: Kind.SyntheticExpression, Parent.Kind: Kind.SpreadElement } => checker.GetRegularTypeOfObjectLiteral(site.Source),
                _ => checker.NativeEntriesGiven(site.Expression, site.Source, site.Target),
            };
            if (checker.IsTypeProfileAssignableTo(source, site.Target, ProfileRules.NativeInterfaces) ||
                !checker.IsTypeAssignableTo(source, site.Target)) continue;
            yield return (site.ErrorNode, checker.MissingFromEntries(source, site.Target) ??
                $"'{Name(source)}' cannot be used as '{Name(site.Target)}'. {NominalOnly}");
        }
    }

    private bool PlainRecord(CheckerType type)
    {
        if ((type.Flags & TypeFlags.Object) == 0 || NativeOf(type) != null ||
            (type.ObjectFlags & ObjectFlags.Class) != 0 || (type.Symbol?.Flags & SymbolFlags.Class) == SymbolFlags.Class ||
            checker.GetIndexInfosOf(type).Count != 0 || checker.GetSignaturesOfType(type, SignatureKind.Call).Count != 0 ||
            checker.GetSignaturesOfType(type, SignatureKind.Construct).Count != 0) return false;
        if ((type.ObjectFlags & ObjectFlags.Mapped) != 0) return true;
        return type.Symbol?.Declarations?.FirstOrDefault() is { } declaration &&
            GetSourceFileOfNode(declaration) is { } file && IsProjectFile(file);
    }

    // Every native interface this one extends, each once; a declaration that extends itself is the checker's error.
    internal IReadOnlyList<Symbol> NativeBasesOf(Symbol native)
    {
        var bases = new List<Symbol>();
        var seen = new HashSet<Symbol> { native };
        Visit(native);
        return bases;

        void Visit(Symbol symbol)
        {
            if ((symbol.Flags & SymbolFlags.Interface) == 0)
                return;   // a map's alias, or statics without an interface
            foreach (var type in checker.GetBaseTypesOf(checker.GetDeclaredTypeOfSymbol(symbol)))
                if (NativeOf(type) is { } @base && seen.Add(@base))
                {
                    bases.Add(@base);
                    Visit(@base);
                }
        }
    }

    // The members a native interface inherits, each with the interface that declares it.
    internal IReadOnlyList<(string Name, Symbol Declarer)> NativeInherited(Symbol native) =>
        [.. NativeBasesOf(native).SelectMany(static @base => NativeInterface.Declaration(@base).Members().Select(static member => member.Name()?.Text)
            .OfType<string>().Distinct().Select(name => (name, @base)))];

    private readonly Dictionary<(CheckerType Key, CheckerType Value), Symbol> maps = [];
    private bool readMaps;
    private Dictionary<(CheckerType Key, CheckerType Value), Symbol> Maps
    {
        get
        {
            if (readMaps) return maps;
            readMaps = true;
            foreach (var alias in (layout.HilScopes?.Keys.AsEnumerable() ?? []).Concat(layout.Files.Select(file => file.File))
                         .SelectMany(file => file.Statements()).Where(NativeInterface.IsAlias))
                if (NativeMapType(alias) is { } type)
                    maps.TryAdd(MapKey(type), Declared(alias.Symbol(), SymbolFlags.Type)!);
            return maps;
        }
    }

    private CheckerType? NativeMapType(Node alias) => alias.TypeParameters().Count == 0 && alias.Type() is { } written &&
        checker.GetTypeFromTypeNode(written) is var type && checker.IsReadonlyMap(type) ? type : null;
    private (CheckerType Key, CheckerType Value) MapKey(CheckerType type) =>
        checker.GetTypeArguments(type) is [var key, var value] ? (key, value) :
            throw new NotSupportedException("A ReadonlyMap needs one key type and one value type.");

    internal Symbol? NativeMap(CheckerType? type) => type != null && checker.IsReadonlyMap(type)
        ? Maps.GetValueOrDefault(MapKey(type)) : null;

    // A generic map parameter or a library compiled without the alias reads
    // a runtime collection. A host map has no such representation.
    internal Node? NativeMapAsTable(Node call)
    {
        if (Maps.Count == 0 || call.ArgumentsList is not { Count: > 0 } arguments ||
            checker.GetResolvedSignatureAt(call).Declaration is not { } signature ||
            GetSourceFileOfNode(signature) is not { } file || !IsProjectFile(file)) return null;
        foreach (var (argument, parameter) in arguments.Zip(signature.Parameters()))
        {
            if (NativeMap(Present(GetTypeOfExpression(argument))) is not { } map || parameter.Symbol() is not { } symbol ||
                Present(checker.GetTypeOfSymbol(symbol)) is not { } type || !checker.IsReadonlyMap(type)) continue;
            if (NativeMap(type) == null || !knowsMap(file, Id(map))) return argument;
        }
        return null;
    }

    // The map a tagged alias names, null when it is not a ReadonlyMap; its key and value are null, with
    // the problem, when they cannot cross. Shared is the other alias of the same type, if there is one.
    internal (NativeValue? Key, NativeValue? Value, string? Problem, Symbol? Shared)? NativeMapAt(Node alias) => NativeMapType(alias) is { } type
        ? Inspect(alias, type) : null;

    private (NativeValue?, NativeValue?, string?, Symbol?) Inspect(Node alias, CheckerType type)
    {
        var positions = MapKey(type);
        var key = Crossing(positions.Key, out var problem);
        // The host compares a key it is given, and a structure would reach it as a new copy each time.
        if (key is not null && !IsNativeKey(key))
            (key, problem) = (null, $"the key '{Name(positions.Key)}' is copied at each call, so the host could not find it again: use a string, a number, a boolean or a native handle");
        var value = Crossing(positions.Value, out var reason);
        if (value?.Absent == true)
            (value, reason) = (null, $"the value '{Name(positions.Value)}' may be absent, and the host's 'get' answers absent for a key it does not have");
        var first = Maps[positions];
        return (key, value, problem ?? reason, first == Declared(alias.Symbol()!) ? null : first);
    }

    private static bool IsNativeKey(NativeValue key) => key switch
    {
        { Scalar: true } or { Kind: NativeKind.Handle } => true,
        { Kind: NativeKind.Union } => key.Parts.All(IsNativeKey),
        _ => false,
    };

    // The key and value of an accepted native map.
    internal (NativeValue Key, NativeValue Value) NativeMapCrossing(Symbol alias) =>
        NativeMapAt(NativeInterface.Declaration(alias)) is (var key, var value, _, _) && key is not null && value is not null ? (key, value) :
            throw new NotSupportedException($"The declaration of native map '{alias.Name}' does not match its native contract.");

    // The interface that declares the member a name reads on a handle, its own or an inherited one, and the declaration.
    internal (Symbol Declarer, Node Member)? NativeMemberOf(Symbol native, string name)
    {
        if (NativeInterface.Member(native, name) is { } own)
            return (native, own);
        foreach (var declarer in NativeBasesOf(native))
            if (NativeInterface.Member(declarer, name) is { } inherited)
                return (declarer, inherited);
        return null;
    }

    internal (Symbol Declarer, Node Member)? NativeIndexerOf(Symbol native) =>
        NativeBasesOf(native).Prepend(native).Select(static declarer => (Declarer: declarer, Member: NativeInterface.Indexer(declarer)))
            .FirstOrDefault(static found => found.Member is not null) is { Member: { } member } found ? (found.Declarer, member) : null;
}
