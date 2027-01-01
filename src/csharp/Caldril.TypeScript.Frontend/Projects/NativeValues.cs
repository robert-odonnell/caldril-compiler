using System.Collections.Immutable;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Projects;

// spec: CMP-NATIVE-003(1,2). Describe the checked types once, including the
// literals and record names the host sees. Only the contracts leave this pass.
internal sealed partial class NativeTypes(Checker checker, ProjectLayout layout, Func<SourceFile, NativeName, bool> knowsMap)
{
    internal sealed record Description(CheckerType Shape, string Name, Node At, Node Declaration, int Ordinal)
    {
        internal required NativeValue Value { get; init; }
        internal ImmutableArray<NativeParameter> Fields { get; set; } = [];
        internal string? Problem { get; set; }
        internal bool IsInstantiation { get; init; }
        internal required ImmutableArray<(string Name, bool IsRequired, ImmutableArray<object> Literals)> Marks { get; init; }
    }

    private readonly Dictionary<CheckerType, Description> nativeRecords = [];
    private readonly Dictionary<NativeValue, Description> descriptions = new(ReferenceEqualityComparer.Instance);
    private HashSet<CheckerType> crossingNow = [];
    internal IEnumerable<Description> NativeRecords => nativeRecords.Values;
    internal NativeName Id(Node declaration, string name)
    {
        var file = GetSourceFileOfNode(declaration)!;
        return new(layout.HilScopes?.GetValueOrDefault(file) ?? file.FileName, name);
    }

    private NativeName Id(Symbol symbol) => Id(NativeInterface.Declaration(symbol), symbol.Name);

    private const TypeFlags AbsentFlags = TypeFlags.Null | TypeFlags.Undefined;
    private const TypeFlags CrossingLiterals = TypeFlags.StringLiteral | TypeFlags.NumberLiteral | TypeFlags.BooleanLiteral;

    // How a value of the type crosses, or null with the reason it does not. This is the one place
    // that admits a type. Only a parameter itself can be `object`.
    private NativeValue? Crossing(CheckerType type, out string? problem, bool isParameter = false)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        IReadOnlyList<CheckerType> members = (type.Flags & TypeFlags.Union) != 0 && (type.Flags & TypeFlags.Enum) == 0 ? type.Types() : [type];
        var present = members.Where(static member => (member.Flags & AbsentFlags) == 0).ToList();
        if (present.Count == 0)
            return No($"'{Name(type)}' has no value to give the host", out problem);
        if (members.Count - present.Count > 1)
            return No($"'{Name(type)}' tells undefined from null, and the host has one absent value: keep one of them", out problem);
        if (Present(type, present, isParameter, out problem) is not { } crossing)
            return null;
        return members.Count == present.Count ? crossing : NativeValue.Of(
            members.Any(static member => (member.Flags & TypeFlags.Null) != 0) ? NativeKind.Nullable : NativeKind.Optional, crossing);
    }

    private static NativeValue? No(string reason, out string? problem)
    {
        problem = reason;
        return null;
    }

    private string Name(CheckerType type) => checker.TypeToString(type);

    private NativeValue? Present(CheckerType type, List<CheckerType> members, bool isParameter, out string? problem)
    {
        problem = null;
        var crossings = new List<NativeValue>();
        if (members.FirstOrDefault(static member => (member.Flags & (TypeFlags.Enum | TypeFlags.EnumLiteral)) != 0) is { } @enum)
            return No($"'{Name(@enum)}' is an enum, whose values the host is not told", out problem);
        var literals = members.Where(static member => (member.Flags & CrossingLiterals) != 0).ToList();
        foreach (var kind in literals.GroupBy(static member => member.Flags & CrossingLiterals))
        {
            var values = kind.Select(static member => LiteralValue(member)).Distinct().ToImmutableArray();
            var scalar = kind.Key == TypeFlags.StringLiteral ? NativeKind.String : kind.Key == TypeFlags.NumberLiteral ? NativeKind.Number : NativeKind.Boolean;
            crossings.Add(new(scalar) { Literals = kind.Key == TypeFlags.BooleanLiteral && values.Length == 2 ? [] : values });
        }
        foreach (var member in members.Except(literals))
        {
            if (isParameter && members.Count == 1 && (member.Flags & TypeFlags.NonPrimitive) != 0)
                return new(NativeKind.Object);
            if (One(member, out problem) is not { } crossing)
                return null;
            crossings.Add(crossing);
        }
        if (crossings.Count == 1)
            return crossings[0];
        return Union(type, crossings, out problem);
    }

    private static object LiteralValue(CheckerType type) => ((LiteralType)type).Value!;

    private NativeValue? One(CheckerType type, out string? problem)
    {
        problem = null;
        if ((type.Flags & (TypeFlags.Number | TypeFlags.String | TypeFlags.Boolean)) != 0)
            return new((type.Flags & TypeFlags.Number) != 0 ? NativeKind.Number :
                (type.Flags & TypeFlags.String) != 0 ? NativeKind.String : NativeKind.Boolean);
        if (NativeOf(type) is { } handle)
            return NativeValue.Handle(Id(handle));
        if ((type.Flags & TypeFlags.NonPrimitive) != 0)
            return No("'object' crosses only as the type of a parameter", out problem);
        if ((type.Flags & TypeFlags.Object) == 0)
            return No($"'{Name(type)}' has no form for the host", out problem);
        if (NativeMap(type) is { } map)
            return new(NativeKind.Map) { Id = Id(map) };
        if (PlainRecord(type))
            return Record(type, out problem)?.Value;
        if (!crossingNow.Add(type))
            return No($"'{Name(type)}' contains itself with no interface or object type on the way", out problem);
        try
        {
            if (Checker.IsTupleType(type))
            {
                if (type.TargetTupleType() is not { FixedLength: > 0, CombinedFlags: ElementFlags.Required })
                    return No($"'{Name(type)}' is a tuple without a fixed number of elements", out problem);
                var elements = ImmutableArray.CreateBuilder<NativeValue>();
                foreach (var argument in checker.GetTypeArguments(type))
                {
                    if (Crossing(argument, out problem) is not { } element)
                        return null;
                    elements.Add(element);
                }
                return new(NativeKind.Tuple) { Parts = elements.ToImmutable() };
            }
            if (checker.IsArrayType(type))
                return Crossing(checker.GetTypeArguments(type)[0], out problem) is { } item ? NativeValue.Of(NativeKind.Array, item) : null;
            // The host does not know the patterns that a dictionary's keys have.
            if (checker.GetDictionaryIndex(type) is { } index && checker.GetPropertiesOf(type).Count == 0 && checker.HasOneEntryType(type))
                return Crossing(index.ValueType, out problem) is { } value
                    ? NativeValue.Of(NativeKind.Dictionary, new(NativeKind.Tuple) { Parts = [new(NativeKind.String), value] }) : null;
            return No($"'{Name(type)}' has no form for the host", out problem);
        }
        finally
        {
            crossingNow.Remove(type);
        }
    }

    private Description? Record(CheckerType type, out string? problem)
    {
        if (nativeRecords.TryGetValue(type, out var known))
        {
            problem = known.Problem;
            return problem is null ? known : null;
        }
        problem = null;
        var symbol = type.Symbol is { } declared && (declared.Flags & SymbolFlags.Interface) != 0 ? declared : type.Alias?.Symbol;
        if (symbol is null)
            return NativeLiteralName(type) is not var (written, owner) ? Reject($"'{Name(type)}' has no name for the host: declare it as an interface", out problem)
                : Fields(type, written, type.Symbol!.Declarations![0], owner, false, out problem);
        if ((symbol.Flags & SymbolFlags.Class) != 0)
            return Reject($"'{symbol.Name}' is also a class", out problem);
        var declaration = NativeRecordDeclaration(symbol);
        var name = symbol.Name;
        if (declaration.TypeParameters().Count != 0)
        {
            if ((symbol.Flags & SymbolFlags.Interface) == 0)
                return Reject($"'{Name(type)}' is generic, and the host is told one closed type: declare an interface for it", out problem);
            if (InstantiatedName(type, declaration, 0, out problem) is not { } instantiated)
                return null;
            name = instantiated;
        }
        if (declaration.Parent is not SourceFile source || !IsProjectFile(source))
            return Reject($"'{Name(type)}' must be declared at the top level of a file of a project", out problem);
        return Fields(type, name, declaration.Name()!, declaration, name != symbol.Name, out problem);
    }

    private const int DeepestTypeArgument = 8;

    // The host's name for an instantiation of a generic interface: the interface's and then its type
    // arguments', as 'Page_string' for Page<string> and 'Pair_IPart_number_array' for Pair<IPart, number[]>.
    // The parts of a union are in alphabetical order, so that every project spells one type alike. An
    // argument without a name, such as a literal, is refused; so is another project's, which could have
    // the name of one of this project's.
    private string? InstantiatedName(CheckerType type, Node declaration, int depth, out string? problem)
    {
        problem = null;
        string? reason = null;   // a local function cannot use an 'out' parameter
        var names = new List<string> { type.Symbol!.Name };
        foreach (var argument in checker.GetTypeArguments(type).Take(declaration.TypeParameters().Count))
        {
            if (Part(argument, depth + 1) is not { } name)
            {
                problem = reason ?? $"the type argument '{Name(argument)}' of '{Name(type)}' has no name for the host: declare an interface that extends '{Name(type)}'";
                return null;
            }
            names.Add(name);
        }
        return string.Join("_", names);

        string? Part(CheckerType part, int at)
        {
            // interface Nest<T> { next?: Nest<T[]>; } has no last type.
            if (at > DeepestTypeArgument)
                return Unnamed($"the type arguments of '{type.Symbol!.Name}' are nested more than {DeepestTypeArgument} deep, so the host has no name for each");
            if ((part.Flags & TypeFlags.String) != 0)
                return "string";
            if ((part.Flags & TypeFlags.Number) != 0)
                return "number";
            if ((part.Flags & TypeFlags.Boolean) != 0)
                return "boolean";
            if ((part.Flags & TypeFlags.Undefined) != 0)
                return "undefined";
            if ((part.Flags & TypeFlags.Null) != 0)
                return "null";
            if (NativeOf(part) is { } handle)
                return Declared(handle, part);
            if (checker.IsArrayType(part))
                return Part(checker.GetTypeArguments(part)[0], at + 1) is { } element ? element + "_array" : null;
            if (NativeMap(part) is { } map)
                return Declared(map, part);
            if (part.Alias is { } alias && alias.Symbol.Declarations![0].TypeParameters().Count == 0)
                return Declared(alias.Symbol, part);
            if ((part.Flags & TypeFlags.Union) != 0 && (part.Flags & TypeFlags.Enum) == 0)
            {
                var members = part.Types().ToList();
                var parts = new List<string>();
                if (members.Count(static member => (member.Flags & TypeFlags.BooleanLiteral) != 0) == 2)
                {
                    members.RemoveAll(static member => (member.Flags & TypeFlags.BooleanLiteral) != 0);
                    parts.Add("boolean");
                }
                foreach (var member in members)
                    if (Part(member, at + 1) is { } name)
                        parts.Add(name);
                    else
                        return null;
                return string.Join("_or_", parts.Order(StringComparer.Ordinal));
            }
            if ((part.Flags & TypeFlags.Object) == 0 || Checker.IsTupleType(part) || part.Symbol is not { } symbol || (symbol.Flags & SymbolFlags.Interface) == 0)
                return null;
            var declared = NativeRecordDeclaration(symbol);
            return Declared(symbol, part) is null ? null : declared.TypeParameters().Count == 0 ? symbol.Name : InstantiatedName(part, declared, at, out reason);
        }

        string? Unnamed(string why)
        {
            reason = why;
            return null;
        }

        string? Declared(Symbol symbol, CheckerType named) =>
            LibraryOf(symbol.Declarations![0]) == LibraryOf(declaration) ? symbol.Name :
                Unnamed($"the type argument '{Name(named)}' belongs to another project than the interface '{type.Symbol!.Name}': declare an interface that extends '{Name(type)}'");
    }

    // An object type written in place is named by the names it is written under: IHost_find_options
    // for a parameter, IHost_find_result, Part_style for a field. Null when it has none, or when it
    // is written under type parameters, where it is not one type. Two under the same names, such as
    // the members of a union, have one name between them, which the check of the records refuses.
    private (string Name, Node Owner)? NativeLiteralName(CheckerType type)
    {
        if (type.Symbol?.Declarations is not [{ Kind: Kind.TypeLiteral } literal])
            return null;
        var names = new Stack<string>();
        for (Node from = literal, node = literal.Parent!; ; (from, node) = (node, node.Parent!))
        {
            switch (node.Kind)
            {
                case Kind.ArrayType or Kind.TupleType or Kind.NamedTupleMember or Kind.UnionType or Kind.ParenthesizedType or
                    Kind.TypeOperator or Kind.TypeReference or Kind.TypeLiteral:
                    continue;
                case Kind.MethodSignature when from.Kind != Kind.Parameter:
                    names.Push("result");
                    break;
                case Kind.MethodSignature or Kind.Parameter or Kind.PropertySignature or Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or
                    Kind.VariableDeclaration:   // a native interface's static members
                    break;
                default:
                    return null;
            }
            if (node.Name() is not { Kind: Kind.Identifier } name || node.TypeParameters().Count != 0)
                return null;
            names.Push(name.Text);
            if (node.Kind == Kind.VariableDeclaration)
                node = node.Parent!.Parent!;
            if (node.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.VariableStatement)
                return node.Parent is SourceFile source && IsProjectFile(source) ? (string.Join("_", names), node) : null;
        }
    }

    private static Description? Reject(string message, out string? problem)
    {
        problem = message;
        return null;
    }

    private bool IsProjectFile(SourceFile source) =>
        layout.Files.Any(file => file.File == source) || layout.HilScopes?.ContainsKey(source) == true;

    private string? LibraryOf(Node declaration) =>
        layout.HilScopes?.GetValueOrDefault(GetSourceFileOfNode(declaration)!)?.Split('/')[0];

    private Description? Fields(CheckerType type, string name, Node at, Node declaration, bool instantiated, out string? problem)
    {
        var record = new Description(type, name, at, declaration, nativeRecords.Count)
        {
            Marks = Marks(type), IsInstantiation = instantiated, Value = new(NativeKind.Record) { Id = Id(declaration, name) },
        };
        descriptions.Add(record.Value, record);
        nativeRecords[type] = record;
        // A type may contain itself through a record: the record is known by now, and is not described again.
        var outside = crossingNow;
        crossingNow = [];
        try
        {
            return Describe(type, record, out problem);
        }
        finally
        {
            crossingNow = outside;
        }
    }

    private ImmutableArray<(string Name, bool IsRequired, ImmutableArray<object> Literals)> Marks(CheckerType type) =>
        [.. checker.GetPropertiesOf(type).Select(property =>
        {
            var value = checker.GetTypeOfSymbol(property);
            IReadOnlyList<CheckerType> members = (value.Flags & TypeFlags.Union) != 0 ? value.Types() : [value];
            var isRequired = (property.Flags & SymbolFlags.Optional) == 0 && members.All(static member => (member.Flags & AbsentFlags) == 0);
            // Literals of one kind, as NativeScalar has them: true | false is any boolean.
            var kind = members[0].Flags & CrossingLiterals;
            var literals = kind != 0 && members.All(member => (member.Flags & CrossingLiterals) == kind) ? members.Select(LiteralValue).Distinct().ToImmutableArray() : [];
            return (property.Name, isRequired, kind == TypeFlags.BooleanLiteral && literals.Length == 2 ? [] : literals);
        })];

    private Description? Describe(CheckerType type, Description record, out string? problem)
    {
        problem = null;
        var fields = ImmutableArray.CreateBuilder<NativeParameter>();
        foreach (var property in OrderedProperties(type))
        {
            var optional = (property.Flags & SymbolFlags.Optional) != 0;
            var value = checker.GetTypeOfSymbol(property);
            var name = $"'{record.Name}.{property.Name}'";
            if ((property.Flags & SymbolFlags.Method) != 0)
            {
                record.Problem = problem = $"{name} is a method, and a record has only values";
                return null;
            }
            if (optional)
                value = checker.RemoveMissingOrUndefinedType(value);
            if (Crossing(value, out var reason) is not { } field)
            {
                record.Problem = problem = $"{name}: {reason}";
                return null;
            }
            if (optional && field.Absent)
            {
                record.Problem = problem = $"{name} may be missing or null, and the host has one absent value: keep '?' or null";
                return null;
            }
            fields.Add(new(property.Name, optional ? NativeValue.Of(NativeKind.Optional, field) : field));
        }
        record.Fields = fields.ToImmutable();
        return record;
    }

    // The declaration whose documentation comment names the record's namespace.
    internal static Node NativeRecordDeclaration(Symbol symbol) =>
        symbol.Declarations!.FirstOrDefault(static declaration => NativeInterface.HasNamespace(declaration)) ?? symbol.Declarations![0];

    // A base's fields come first, as a Caldril record that extends another lays them out.
    private List<Symbol> OrderedProperties(CheckerType type)
    {
        var all = checker.GetPropertiesOf(type);
        var names = new List<string>();
        Visit(type);
        return [.. all.OrderBy(property => names.IndexOf(property.Name) is var at && at < 0 ? int.MaxValue : at)];

        void Visit(CheckerType from)
        {
            if (from.Symbol is { } symbol && (symbol.Flags & SymbolFlags.Interface) != 0)
                foreach (var @base in checker.GetBaseTypesOf(from))
                    Visit(@base);
            foreach (var property in checker.GetPropertiesOf(from))
                if (!names.Contains(property.Name))
                    names.Add(property.Name);
        }
    }

    // A union crosses when each value has one member at run time. The host's own object is never one of the program's. Records are told apart by a literal
    // field, or by a required field the other does not declare; the one with more required fields is
    // tested first, so that a value with them all is never taken for the smaller one.
    private NativeValue? Union(CheckerType type, List<NativeValue> members, out string? problem)
    {
        problem = null;
        if (members.FirstOrDefault(static member => !member.Scalar && member.Kind is not (NativeKind.Record or NativeKind.Array or NativeKind.Handle)) is { } other)
            return No($"'{Name(type)}' has the member '{other.Kind}', and only records, one array, one native interface and primitives are told apart in a union", out problem);
        if (members.Where(m => m.Kind == NativeKind.Array).Skip(1).Any())
            return No($"'{Name(type)}' has two array members, which the host does not tell apart", out problem);
        var records = members.Where(m => m.Kind == NativeKind.Record).Select(member => descriptions[member]).ToList();
        for (var i = 0; i < records.Count; i++)
            for (var j = i + 1; j < records.Count; j++)
                if (!ToldApart(records[i], records[j]))
                    return No($"'{Name(type)}': '{records[i].Name}' and '{records[j].Name}' are not told apart by a literal field with different values, " +
                        "or by a required field that only one of them has", out problem);
        return new(NativeKind.Union)
        {
            Parts = [.. members.OrderByDescending(m => descriptions.TryGetValue(m, out var record)
                ? record.Marks.Count(static mark => mark.IsRequired) : -1)],
        };
    }

    private static bool ToldApart(Description a, Description b)
    {
        return a.Marks.Any(mark => !mark.Literals.IsEmpty && b.Marks.Any(other => other.Name == mark.Name &&
            !other.Literals.IsEmpty && !mark.Literals.Intersect(other.Literals).Any())) || Has(a, b) || Has(b, a);

        static bool Has(Description one, Description other) =>
            one.Marks.Any(mark => mark.IsRequired && other.Marks.All(declared => declared.Name != mark.Name));
    }

    // An optional parameter crosses as its annotation's type, or absent. The checker's own type for it
    // adds undefined, which the '?' already says.
    internal NativeValue? NativeParameterCrossing(Node parameter, out string? problem) => AskCrossing(out problem, () =>
    {
        var optional = parameter.QuestionTokenSlot is not null && parameter.Type() is not null;
        var type = optional ? checker.GetTypeFromTypeNode(parameter.Type()!) : checker.GetTypeOfSymbol(parameter.Symbol()!);
        var crossing = Crossing(type, out var reason, isParameter: true);
        if (!optional || crossing is null)
            return (crossing, reason);
        return crossing.Absent ? (null, "it may be omitted or absent, and the host has one absent value: keep '?' or the absent type")
            : (NativeValue.Of(NativeKind.Optional, crossing), null);
    });

    // Null without a problem for void.
    internal NativeValue? NativeResultCrossing(Node method, out string? problem) => AskCrossing(out problem, () =>
        checker.GetReturnTypeOfSignature(checker.GetSignatureFromDeclarationOf(method)) is var result && (result.Flags & TypeFlags.Void) != 0
            ? (null, null) : (Crossing(result, out var reason), reason));

    // A property has one type, for its getter and its setter.
    internal NativeValue? NativePropertyCrossing(Node member, out string? problem) => AskCrossing(out problem, () =>
        (Crossing(checker.GetTypeOfSymbol(member.Symbol()!), out var reason), reason));

    internal NativeValue? NativeSetterCrossing(Node parameter, out string? problem) => AskCrossing(out problem, () =>
        (Crossing(checker.GetTypeOfSymbol(parameter.Symbol()!), out var reason), reason));

    // The key and value of an index signature. The value may be declared absent.
    internal (NativeValue Key, NativeValue Value)? NativeIndexCrossing(Node index, out string? problem)
    {
        var key = AskCrossing(out problem, () => (Crossing(checker.GetTypeOfSymbol(index.Parameters()[0].Symbol()!), out var reason), reason));
        if (key is null)
            return null;
        if (key.Kind is not (NativeKind.String or NativeKind.Number))
        {
            problem = "its key is neither a string nor a number";
            return null;
        }
        var value = AskCrossing(out problem, () => index.Type() is { } written
            ? (Crossing(checker.GetTypeFromTypeNode(written), out var reason), reason) : (null, "it states no value type"));
        return value is null ? null : (key, value);
    }

    private static NativeValue? AskCrossing(out string? problem, Func<(NativeValue?, string?)> find)
    {
        var (found, reason) = find();
        problem = reason;
        return found;
    }
}
