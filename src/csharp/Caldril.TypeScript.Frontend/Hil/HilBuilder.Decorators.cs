using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// Decorators, by the proposal for the standard or by TypeScript's own rules (`experimentalDecorators`), and what
// `emitDecoratorMetadata` says of the types of what is decorated. Both do what TypeScript compiles them to: one that it
// says cannot be there is left out.
internal sealed partial class HilBuilder
{
    private DecoratorRules? RulesOf(Node @class) => !@class.Members().Prepend(@class).Any(at => Decorators(at, @class).Any()) ? null
        : options.ExperimentalDecorators ? DecoratorRules.Experimental : DecoratorRules.Standard;

    // The decorators of a class or a member, each with the parameter it is on, in the order in which they are worked out.
    private IEnumerable<(Node Decorator, int? Parameter)> Decorators(Node at, Node @class)
    {
        if (!options.ExperimentalDecorators)
            return at == @class || at.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(at, ModifierFlags.Abstract | ModifierFlags.Ambient) || at.Kind != Kind.Constructor && at.BodySlot is not null ? Of(at) : [];
        // TypeScript's own are for a class that is declared, and not for names that begin with #.
        if (@class.Kind != Kind.ClassDeclaration || at.NameSlot is { Kind: Kind.PrivateIdentifier })
            return [];
        if (at == @class)
            return Of(at).Concat(OnParameters(Constructor(@class)));
        if (at.Kind == Kind.PropertyDeclaration)
            return Of(at);
        if (at.BodySlot is null || at.Kind == Kind.Constructor)
            return [];
        if (at.Kind == Kind.MethodDeclaration)
            return Of(at).Concat(OnParameters(at));
        // A getter and its setter are one member. It has those of the first that has any, and with them those of the setter's parameter.
        var pair = Pair(at, @class);
        return at.Kind is Kind.GetAccessor or Kind.SetAccessor && at == pair.FirstOrDefault(static one => Of(one).Any())
            ? Of(at).Concat(OnParameters(pair.FirstOrDefault(static one => one.Kind == Kind.SetAccessor))) : [];

        static IEnumerable<(Node, int?)> Of(Node node) => (node.Modifiers() ?? []).Where(static modifier => modifier.Kind == Kind.Decorator).Select(static one => (one, (int?)null));
        static IEnumerable<(Node, int?)> OnParameters(Node? function) => (function?.Parameters() ?? []).Where(static parameter => !Checker.IsThisParameter(parameter))
            .SelectMany(static (parameter, place) => Of(parameter).Select(one => (one.Item1, (int?)place)));
    }

    private static Node? Constructor(Node @class) => @class.Members().FirstOrDefault(static member => member.Kind == Kind.Constructor && member.BodySlot is not null);

    private List<Node> Pair(Node accessor, Node @class) => [.. @class.Members().Where(one => one.Kind is Kind.GetAccessor or Kind.SetAccessor && one.BodySlot is not null &&
        HasSyntacticModifier(one, ModifierFlags.Static) == HasSyntacticModifier(accessor, ModifierFlags.Static) && (one == accessor || MemberName(one.NameSlot!) is { } name && name == MemberName(accessor.NameSlot!)))];

    // Works them out.
    private List<Part> Decorating(Node at, Node @class) => [.. Decorators(at, @class).ToList().Select(one =>
        new Part(PartKind.Item, null, Value(one.Decorator.ExpressionSlot!), one.Parameter is { } place ? new Operand.Constant($"{place}", Kinds.Number) : null))];

    // Calls them. The members come first, by the standard all that are no fields before those that are, and static ones
    // before the others; by TypeScript's own rules the others before the static ones. The class is last. The result is the
    // class as it is then.
    private Operand Decorate(Node node, Class made, Operand value, Dictionary<Node, List<Part>> worked)
    {
        var isStandard = made.Decorators == DecoratorRules.Standard;
        foreach (var member in node.Members().Where(member => Decorators(member, node).Any()).OrderBy(member => (isStandard && KindOf(member) == "field", HasSyntacticModifier(member, ModifierFlags.Static) != isStandard)))
            Emit(new Op(OpKind.Decorate)
            {
                Class = made, Name = MemberName(member.NameSlot!), Detail = (HasSyntacticModifier(member, ModifierFlags.Static) ? "static " : "") + KindOf(member),
                Operands = keysOf.TryGetValue(member, out var key) ? [value, key] : [value], Parts = isStandard ? worked[member] : [.. Decorating(member, node), .. MetadataOf(member, node)], At = At(Decorators(member, node).First().Decorator),
            });
        if (Decorators(node, node).ToList() is not [var first, ..])
            return value;
        var op = new Op(OpKind.Decorate) { Class = made, Detail = "class", Operands = [value], Parts = isStandard ? worked[node] : [.. Decorating(node, node), .. MetadataOf(node, node)], At = At(first.Decorator) };
        if (made.IsMadeAnew)
            return Emit(op, T(TypeAt(node)));
        Emit(op);
        return value;

        static string KindOf(Node member) => member.Kind switch
        {
            Kind.MethodDeclaration => "method",
            Kind.GetAccessor => "getter",
            Kind.SetAccessor => "setter",
            _ => HasSyntacticModifier(member, ModifierFlags.Accessor) ? "accessor" : "field",
        };
    }

    // ---- what the types are ------------------------------------------------------------------

    // What a type is at run time, as far as metadata says it: a name of the library, a class by its name, one that may not
    // be there, or undefined where it is none of these.
    private readonly record struct Said(string? Library, Node? Name = null, bool IsDoubtful = false)
    {
        internal bool IsSame(Said other) => Library == other.Library && IsDoubtful == other.IsDoubtful && (Name is null ? other.Name is null : other.Name is not null && SourceText(Name) == SourceText(other.Name));
    }

    private static readonly Said Whatever = new("Object"), None = new(null);

    // `design:type`, `design:paramtypes` and `design:returntype`, where TypeScript writes them.
    private List<Part> MetadataOf(Node at, Node @class)
    {
        if (!options.EmitDecoratorMetadata) return [];
        List<Part> said = [];
        if (at != @class)
            said.Add(new(PartKind.Member, "design:type", Given(at.Kind switch
            {
                Kind.PropertyDeclaration => SaidOf(at.TypeSlot, at, false),
                Kind.MethodDeclaration => new("Function"),
                _ => SaidOf(TypeOfPair(at), at, false),
            }, at)));
        var function = at == @class ? Constructor(@class) : at.Kind == Kind.PropertyDeclaration ? null : at;
        if (function is not null)
        {
            var parameters = (at.Kind == Kind.GetAccessor && Pair(at, @class).Find(static one => one.Kind == Kind.SetAccessor) is { } setter ? setter : function).Parameters().Where(static parameter => !Checker.IsThisParameter(parameter));
            var types = parameters.Select(parameter => Given(SaidOf(parameter.DotDotDotTokenSlot is null ? parameter.TypeSlot : ItemOf(parameter.TypeSlot), at, false), at)).ToList();
            said.Add(new(PartKind.Member, "design:paramtypes", Emit(new Op(OpKind.Array) { Parts = [.. types.Select(static type => new Part(PartKind.Item, null, type))], Detail = Op.Added, At = At(at) }, new("Function[]", Kinds.Array))));
        }
        if (at.Kind == Kind.MethodDeclaration)
            said.Add(new(PartKind.Member, "design:returntype", Given(at.TypeSlot is { } type ? SaidOf(type, at, false) : HasSyntacticModifier(at, ModifierFlags.Async) ? new("Promise") : None, at)));
        return said;

        Node? TypeOfPair(Node accessor)
        {
            var pair = Pair(accessor, @class);
            return pair.Find(static one => one.Kind == Kind.SetAccessor)?.Parameters().FirstOrDefault(static parameter => !Checker.IsThisParameter(parameter))?.TypeSlot ?? pair.Find(static one => one.Kind == Kind.GetAccessor)?.TypeSlot;
        }

        // The type of the items of a rest parameter.
        static Node? ItemOf(Node? list) => list?.Kind switch { Kind.ArrayType => list.TypeSlot, Kind.TypeReference => list.TypeArguments().FirstOrDefault(), _ => null };
    }

    private Said SaidOf(Node? type, Node at, bool isBranch)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type is null) return Whatever;
        type = Checker.SkipTypeParentheses(type);
        switch (type.Kind)
        {
            case Kind.VoidKeyword or Kind.UndefinedKeyword or Kind.NeverKeyword: return None;
            case Kind.FunctionType or Kind.ConstructorType: return new("Function");
            case Kind.ArrayType or Kind.TupleType: return new("Array");
            case Kind.TypePredicate: return type.Children.Any(static child => child.Kind == Kind.AssertsKeyword) ? None : new("Boolean");
            case Kind.BooleanKeyword: return new("Boolean");
            case Kind.TemplateLiteralType or Kind.StringKeyword: return new("String");
            case Kind.NumberKeyword: return new("Number");
            case Kind.BigIntKeyword: return new("BigInt");
            case Kind.SymbolKeyword: return new("Symbol");
            case Kind.LiteralType:
                var literal = type.ExpressionSlot!;
                return (literal.Kind == Kind.PrefixUnaryExpression ? literal.ExpressionSlot! : literal).Kind switch
                {
                    Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral => new("String"),
                    Kind.NumericLiteral => new("Number"),
                    Kind.BigIntLiteral => new("BigInt"),
                    Kind.TrueKeyword or Kind.FalseKeyword => new("Boolean"),
                    _ => None,
                };
            case Kind.TypeReference: return Meant(type.NameSlot!, at, isBranch);
            case Kind.IntersectionType: return Common(type.TypesList!, true, at, isBranch);
            case Kind.UnionType: return Common(type.TypesList!, false, at, isBranch);
            case Kind.ConditionalType: return Common([type.TrueTypeSlot!, type.FalseTypeSlot!], false, at, true);
            case Kind.TypeOperator when type.OperatorKind == Kind.ReadonlyKeyword: return SaidOf(type.TypeSlot, at, isBranch);
            case Kind.JSDocNullableType or Kind.JSDocNonNullableType or Kind.JSDocOptionalType: return SaidOf(type.TypeSlot, at, isBranch);
            default: return Whatever;
        }
    }

    // What all of them are, or an object.
    private Said Common(IReadOnlyList<Node> types, bool isIntersection, Node at, bool isBranch)
    {
        Said? common = null;
        foreach (var one in types.Select(Checker.SkipTypeParentheses))
        {
            if (one.Kind == Kind.NeverKeyword)
            {
                if (isIntersection) return None;
                continue;
            }
            if (one.Kind == Kind.UnknownKeyword)
            {
                if (!isIntersection) return Whatever;
                continue;
            }
            if (one.Kind == Kind.AnyKeyword) return Whatever;
            if (!options.GetStrictOptionValue(options.StrictNullChecks) && one is { Kind: Kind.UndefinedKeyword } or { Kind: Kind.LiteralType, ExpressionSlot.Kind: Kind.NullKeyword }) continue;
            var said = SaidOf(one, at, isBranch);
            if (said.Library == "Object" || common is { } known && !known.IsSame(said)) return Whatever;
            common ??= said;
        }
        return common ?? None;
    }

    // What a name of a type means at run time. A class is there, and so is a variable that makes objects of that type.
    private Said Meant(Node name, Node at, bool isBranch)
    {
        var (value, meant) = (checker.ResolveEntityName(name, SymbolFlags.Value, true, true, at), checker.ResolveEntityName(name, SymbolFlags.Type, true, true, at));
        var root = name.Kind == Kind.QualifiedName ? checker.ResolveEntityName(First(name), SymbolFlags.Value, true, true, at) : null;
        var isOnlyType = root is not null && Declarations(root) is { Count: > 0 } declared && declared.All(Checker.IsTypeOnlyImportOrExportDeclaration) ||
            value is not null && checker.GetTypeOnlyAliasDeclarationEx(value, SymbolFlags.Value) is not null || meant is not null && checker.GetTypeOnlyAliasDeclarationEx(meant, SymbolFlags.Type) is not null;
        (value, meant) = (Followed(value), Followed(meant));
        if (value is not null && value == meant && checker.IsConstructorType(checker.GetTypeOfSymbol(value)))
            return isOnlyType ? new("Function") : new(null, name);
        if (meant is null || checker.GetDeclaredTypeOfSymbol(meant) is var type && checker.IsErrorType(type))
            return isOnlyType || isBranch ? Whatever : new(null, name, true);
        return (type.Flags & TypeFlags.AnyOrUnknown) != 0 ? Whatever
            : Is(TypeFlags.Void | TypeFlags.Nullable | TypeFlags.Never) ? None
            : Is(TypeFlags.BooleanLike) ? new("Boolean")
            : Is(TypeFlags.NumberLike) ? new("Number")
            : Is(TypeFlags.BigIntLike) ? new("BigInt")
            : Is(TypeFlags.StringLike) ? new("String")
            : Checker.IsTupleType(type) ? new("Array")
            : Is(TypeFlags.ESSymbolLike) ? new("Symbol")
            : checker.IsFunctionType(type) ? new("Function")
            : checker.IsArrayType(type) ? new("Array") : Whatever;

        bool Is(TypeFlags kind) => checker.IsTypeAssignableToKind(type, kind);
        Symbol? Followed(Symbol? symbol) => symbol is not null && (symbol.Flags & SymbolFlags.Alias) != 0 ? checker.ResolveAlias(symbol) : symbol;
    }

    private static Node First(Node name) => name.Kind == Kind.QualifiedName ? First(name.LeftSlot!) : name.Kind == Kind.PropertyAccessExpression ? First(SkipParentheses(name.ExpressionSlot!)) : name;

    // What a name means at a place where only TypeScript has it. An import is used by it.
    private Symbol? Added(Node name, Node at)
    {
        if (checker.ResolveEntityName(First(name), SymbolFlags.Value | SymbolFlags.Alias, true, true, at) is { } import && (import.Flags & SymbolFlags.Alias) != 0)
            usedImports.Add(import);
        return checker.ResolveEntityName(name, SymbolFlags.Value, true, false, at) is { } symbol ? Declared(symbol) : null;
    }

    // The value of what was said. An import that is only used here is used as a value all the same.
    private Operand Given(Said said, Node at)
    {
        if (said.Library is { } library) return new Operand.Outside(library);
        if (said.Name is not { } name) return Operand.Undefined;
        var symbol = Added(name, at);
        if (!said.IsDoubtful && symbol is not null)
        {
            if (Code(symbol) is { } code) return code;
            if (VariableOf(symbol) is { } variable) return ValueOf(variable, name);
            if (IsLibrary(symbol)) return new Operand.Outside(SourceText(name));
        }
        // It may not be there, or be no class: `typeof X === "function" ? X : Object`.
        var from = symbol is not null && !checker.IsUnknownSymbol(symbol) ? PackageOf(symbol, First(name)) : ImportedFrom(First(name));
        var found = Emit(new Op(OpKind.Global) { Name = from is null ? SourceText(name) : $"{from}#{SourceText(name)}", IsOpen = said.IsDoubtful, Detail = said.IsDoubtful ? IfThere : null, At = At(name) }, new("any", Kinds.Any));
        if (!said.IsDoubtful) return found;
        var kind = Emit(new Op(OpKind.TypeOf) { Operands = [found], Detail = Op.Added, At = At(name) }, TypeRef.Textual);
        var isClass = Emit(new Op(OpKind.Same) { Name = "===", Operands = [kind, new Operand.Constant("\"function\"", Kinds.String)], Detail = Op.Added, At = At(name) }, TypeRef.Boolean);
        return Choose(isClass, () => found, static () => new Operand.Outside("Object"), new("any", Kinds.Any), name);
    }
}
