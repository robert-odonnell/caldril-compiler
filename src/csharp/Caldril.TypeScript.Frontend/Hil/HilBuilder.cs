using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Function = Caldril.Hil.Function;
using Module = Caldril.Hil.Module;
using Program = Caldril.Hil.Program;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

// Describes a checked program as it means in JavaScript. Each function is lowered once, in the order it is met.
internal sealed partial class HilBuilder
{
    private readonly Checker checker;
    private readonly ScriptContext? script;
    private readonly HashSet<Node> visible = [];

    private static bool Direct(Node node) => node.Kind == Kind.CallExpression && !IsOptionalChain(node) &&
        WithoutClaims(node.ExpressionSlot!) is { Kind: Kind.Identifier, Text: "eval" };
    private readonly CompilerOptions options;
    private readonly IReadOnlyList<SourceFile> files;
    private readonly HashSet<SourceFile> own;
    private readonly HilShapes shapes, storage;
    private readonly Dictionary<SourceFile, Module> modules = [];
    private readonly Dictionary<Node, Function> functions = [];
    private readonly Dictionary<Node, Class> classes = [];
    private readonly Dictionary<Symbol, Variable> variables = [];
    // How many variables of each name a function has.
    private readonly Dictionary<(Function, string), int> nameCounts = [];
    private readonly Dictionary<Function, Variable> receivers = [];
    private readonly Dictionary<Type, TypeRef> types = [];
    private readonly HashSet<Symbol> changed = [], captured = [], writtenByCapture = [];
    private readonly HashSet<Symbol> usedBindings = [];
    private readonly Dictionary<Symbol, List<Node>> derived = [];
    private readonly Dictionary<string, int> names = new(StringComparer.Ordinal);
    private readonly Queue<(Node? Node, Function Function, Action Body)> pending = new();
    private int nextFunction;

    // What is being lowered.
    private Function function = null!;
    private List<Op> ops = null!;
    private int temps, labels, testing;
    private Past past = Past.Start;
    private Dictionary<string, Past> tests = [];
    // The tests made of all that is declared, and what was known before. TypeScript still adds that to what they find.
    private Dictionary<string, (Past At, Past? Before)> wholeTests = [];
    private Dictionary<(Variable, Type), Operand.Temp> narrowed = [];
    private readonly Stack<(string Label, Node Statement, bool IsLoop)> leaving = new();

    private readonly CancellationToken cancellation;

    internal HilBuilder(Checker checker, IReadOnlyList<SourceFile> files, CompilerOptions options, ScriptContext? script, CancellationToken cancellation)
    {
        this.script = script;
        this.options = options;
        this.cancellation = cancellation;
        this.checker = checker;
        this.files = files;
        own = [.. files];
        shapes = new(checker, IsLibrary, TypeAt, NeedsObject);
        storage = new(checker, IsLibrary, TypeAt, NeedsObject, symbol =>
            ClassName(symbol) ?? (Project?.Definition(symbol) as Operand.Made)?.Class.Name);
        storage.NativeMap = type => Project?.NativeMap(type);
    }

    // spec: CMP-HIL-003(2)
    internal Program Build(string name)
    {
        foreach (var file in files)
            Survey(file);
        checker.CarryReads(own.Contains, changed.Contains);
        foreach (var file in files)
        {
            var start = new Function(nextFunction++, Unique(System.IO.Path.GetFileNameWithoutExtension(file.FileName)), FunctionKind.Module, file.FileName) { At = At(file), IsStrict = IsStrict(file) };
            functions[file] = start;
            modules[file] = new(file.FileName, start) { IsScript = !IsExternalModule(file), IsCommonJs = file.Format == JavaScriptFormat.Unsaid ? IsExternalModule(file) && checker.GetEmitModuleFormatOfFile(file) == ModuleKind.CommonJS : file.Format == JavaScriptFormat.CommonJs };
            modules[file].Functions.Add(start);
        }
        foreach (var file in files)
        {
            var start = functions[file];
            Lower(start, () => Statements(file.Statements()));
            start.IsAsync = Program.Walk(start.Body).Any(static op => op.Kind == OpKind.Await || op is { Kind: OpKind.ForEach, Name: "await of" } or { Kind: OpKind.Using, Detail: "await" });
            while (pending.TryDequeue(out var next))
                Lower(next.Function, next.Body);
        }
        // By now every function has its name and its place.
        foreach (var file in files)
            Links(file, modules[file]);
        while (pending.TryDequeue(out var next))
            Lower(next.Function, next.Body);
        return new(name, [.. files.Select(file => modules[file])]);
    }

    // Holds what was made against the source (HilOrder).
    // spec: CMP-HIL-003(3)
    internal void Compare(Program program)
    {
        var order = new HilOrder(At, IsQualifiedName, IsQualified, FactoryExport, node => MayBeObject(node),
            node => node.Symbol() is { } symbol && NamespaceObject(Declared(symbol)), options.ExperimentalDecorators, options.UseDefineForClassFields != false);
        foreach (var (node, made) in functions.Where(static entry => entry.Key is SourceFile || entry.Key.BodySlot is not null))
            Note(made, node, false);
        foreach (var ((@class, isStatic), made) in memberCode)
            Note(made, @class, isStatic);

        void Note(Function made, Node node, bool isStatic)
        {
            if (own.Contains(GetSourceFileOfNode(node)!) && order.Check(made, node, isStatic) is { } difference)
                program.Differences.Add($"@{made.Name} ({made.At}): {difference}");
        }
    }

    // `Color.Red`, `Math.PI`, `ns.x`: a name with a dot, and not a member of an object that the program made.
    private bool IsQualifiedName(Node access) => access.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && SkipParentheses(access.ExpressionSlot!) is var owner && IsNamed(owner) && (IsInNamespace(access, owner) ||
        SymbolOf(owner) is { } container && ((container.Flags & SymbolFlags.Enum) != 0 || owner.Kind == Kind.Identifier && IsLibrary(container)) || ClassNamed(access) is not null && !OnRuntimeNamespace(access));

    private void Lower(Function next, Action body)
    {
        (function, ops, temps, labels, testing, past) = (next, next.Body, 0, 0, 0, new([]));
        (tests, wholeTests, asked, narrowed) = ([], [], [], []);
        leaving.Clear();
        body();
        if (liftedDeclarations.Count != 0)
        {
            next.Body.InsertRange(next.ParameterSteps, liftedDeclarations.Values);
            liftedDeclarations.Clear();
        }
    }

    // Which variables change, and which classes extend which: asked before anything is lowered.
    private void Survey(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node is { Kind: Kind.VariableDeclaration, InitializerSlot: not null } && node.Symbol() is { } declaredVar &&
            (declaredVar.Flags & SymbolFlags.Function) != 0) changed.Add(Declared(declaredVar));
        if (node is { Kind: Kind.ExportSpecifier, IsTypeOnly: false, Parent.Parent.ModuleSpecifierSlot: null } &&
            node.Symbol() is { } export && checker.GetImmediateAliasedSymbolOf(export) is { ValueDeclaration: { } sourceBinding } localBinding &&
            (sourceBinding.Kind == Kind.BindingElement || LocalRewrites != null && sourceBinding.Kind == Kind.VariableDeclaration))
        {
            if (sourceBinding.Kind == Kind.BindingElement) usedBindings.Add(Declared(localBinding));
            if (LocalRewrites != null) exportedLocals.Add(Declared(localBinding));
        }
        if (node.Kind == Kind.Identifier && node.Parent is { } parent && IsUse(node, parent))
        {
            var counts = parent.Kind is Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression && parent.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken;
            if (checker.GetResolvedSymbol(node) is { } used && (used.Flags & SymbolFlags.Alias) != 0)
                usedImports.Add(used);
            // `arguments[0] = 1` can be anywhere in it, and changes the parameter too.
            if (node.Text == "arguments" && Around(parent, static at => IsFunctionLikeDeclaration(at) && at.Kind != Kind.ArrowFunction) is { } called && SharesArguments(called))
                changed.UnionWith(called.Parameters().Select(static parameter => parameter.Symbol()).OfType<Symbol>().Select(Declared));
            if (Named(node) is { } target)
            {
                if (target.ValueDeclaration?.Kind == Kind.BindingElement) usedBindings.Add(target);
                if (LocalRewrites != null && target.ValueDeclaration is { Kind: Kind.VariableDeclaration or Kind.BindingElement } local &&
                    node.Pos < GetRootDeclaration(local).End)
                    earlyLocals.Add(target);
                SurveyLinkedWrites(target);
                SurveyOverload(node, target);
                if ((counts || IsTarget(node)) && !IsFixed(node))
                {
                    changed.Add(target);
                    if (target.ValueDeclaration is { } source && Holder(node) != Holder(source))
                        writtenByCapture.Add(target);
                    Direction(node, target);
                }
                if ((target.Flags & (SymbolFlags.Variable | SymbolFlags.Class)) != 0 && target.ValueDeclaration is { } declared && Holder(node) != Holder(declared))
                    captured.Add(target);
            }
        }
        if (node.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && (IsTarget(node) ||
            node.Parent is { Kind: Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression, OperatorKind: Kind.PlusPlusToken or Kind.MinusMinusToken }) && MemberOf(node, checker.GetNonNullableType(TypeAt(node.ExpressionSlot!))) is { } member)
            changed.UnionWith(Roots(member));
        if (node.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
        {
            if (SymbolOf(node) is { } property)
            {
                SurveyLinkedWrites(property);
                SurveyOverload(node, property);
            }
            Writing(node);
        }
        if (node.Kind == Kind.CallExpression) Filling(node);
        if (Direct(node))
        {
            // Even a binding that no other expression mentions can escape through the string.
            for (var at = node.Parent; at != null; at = at.Parent)
            {
                if (!visible.Add(at)) break;
                foreach (var (_, local) in at.Locals()?.All() ?? [])
                {
                    if ((local.Flags & (SymbolFlags.Variable | SymbolFlags.Class | SymbolFlags.Function)) == 0) continue;
                    var symbol = Declared(local);
                    captured.Add(symbol);
                    if (symbol.ValueDeclaration is { } declaration && (GetCombinedNodeFlags(declaration) & NodeFlags.Const) == 0)
                    {
                        changed.Add(symbol);
                        writtenByCapture.Add(symbol);
                    }
                }
            }
        }
        if (IsClassLike(node) && Extended(node) is { } extends && SymbolOf(extends) is { } @base)
            (derived.TryGetValue(@base, out var list) ? list : derived[@base] = []).Add(node);
        foreach (var child in node.Children)
            Survey(child);
    }

    // Whether nothing can give the name another value, though the program tries: a constant, an import or a function's own name.
    private bool IsFixed(Node name)
    {
        // spec: CMP-HIL-006(12). The module's own bindings are readonly
        // through its import. A namespace it contains keeps its own rules.
        if (name.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
            return SymbolOf(name.ExpressionSlot!) is { } owner && Declarations(owner).Any(static d => d is SourceFile);
        return name.Kind == Kind.Identifier && InnerClass(name) is not null ||
            checker.GetResolvedSymbol(name) is { } symbol && (Declarations(symbol).Any(static one => one.Kind is Kind.ImportSpecifier or Kind.ImportClause or Kind.NamespaceImport) ||
                symbol.ValueDeclaration is { } declared && (declared.Kind == Kind.FunctionExpression || (symbol.Flags & SymbolFlags.BlockScopedVariable) != 0 && (GetCombinedNodeFlags(declared) & NodeFlags.BlockScoped) is not (0 or NodeFlags.Let)));
    }

    // Whether a name stands for a variable. That of a member or of a key does not, though there can be a variable called
    // the same, and to look for one that is not there takes the checker through every name there is.
    private static bool IsUse(Node name, Node parent) => parent.Kind switch
    {
        _ when IsTypeNode(parent) => false,
        Kind.PropertyAccessExpression => parent.ExpressionSlot == name,
        Kind.ShorthandPropertyAssignment => true,
        Kind.MetaProperty => false,
        Kind.JsxOpeningElement or Kind.JsxSelfClosingElement or Kind.JsxClosingElement when name.Text is [>= 'a' and <= 'z', ..] => false,
        _ => IsExpressionNode(name),
    };

    private static Node? Holder(Node node) => Around(node, static at => IsFunctionLikeDeclaration(at) || at.Kind is Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration or Kind.SourceFile);

    // The nearest node around one that is asked for, itself included, by where its code runs. The key of a member and its
    // decorators are worked out where the class or the object is made, and not in the member.
    private static Node? Around(Node? node, Func<Node, bool> isWanted)
    {
        for (var at = node; at is not null; at = Outward(at))
            if (isWanted(at)) return at;
        return null;
    }

    private static Node? Outward(Node at) => at.Kind switch
    {
        Kind.ComputedPropertyName when at.Parent is { Parent: { } holder } member && (IsClassLike(holder) || holder.Kind == Kind.ObjectLiteralExpression) => IsClassLike(holder) ? holder.Parent : holder,
        Kind.Decorator when at.Parent is { } decorated => IsClassLike(decorated) ? decorated.Parent : Around(decorated, IsClassLike)?.Parent,
        _ => at.Parent,
    };

    private static Node? Extended(Node @class) => @class.HeritageClausesList?.FirstOrDefault(static clause => clause.OperatorKind == Kind.ExtendsKeyword)?.TypesList?.FirstOrDefault()?.ExpressionSlot;

    // ---- places, types and names -------------------------------------------------------------

    private Place At(Node node)
    {
        var file = GetSourceFileOfNode(node)!;
        return At(file, Math.Min(Start(node, file), file.SourceText.Length), node.End) with { Origin = Origin(node), Form = FormOf(node), In = SkipOuterParentheses(node).Parent is { } around ? FormOf(around) : null };
    }

    private static Node SkipOuterParentheses(Node node)
    {
        while (node.Parent is { Kind: Kind.ParenthesizedExpression } outer) node = outer;
        return node;
    }

    // What TypeScript calls it, and for an operator which one it is.
    private static string FormOf(Node node) => node.Kind switch
    {
        Kind.BinaryExpression => forms.GetOrAdd((node.Kind, node.OperatorTokenSlot!.Kind), static key => Checker.TokenToString(key.Item2)),
        Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression => forms.GetOrAdd((node.Kind, node.OperatorKind), static key => key.Item1 == Kind.PrefixUnaryExpression ? Checker.TokenToString(key.Item2) + "x" : "x" + Checker.TokenToString(key.Item2)),
        _ => forms.GetOrAdd((node.Kind, Kind.Unknown), static key => key.Item1.ToString()),
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Kind, Kind), string> forms = [];

    internal static Place At(SourceFile file, int position, int end = 0)
    {
        var (line, column) = ErrorRanges.GetLineAndCharacterOfPosition(file, position);
        return new(file.FileName, line + 1, column + 1, position, end);
    }

    private static int Start(Node node, SourceFile file) => node is SourceFile ? 0 : ErrorRanges.GetTokenPosOfNode(node, file);

    // A declaration can have modifiers outside the function or class itself.
    // Keep a slice so that nested functions share the original text.
    private static ReadOnlyMemory<char> SourceOf(Node node, SourceFile file)
    {
        if (System.IO.Path.GetExtension(file.FileName).ToLowerInvariant() is not (".js" or ".cjs" or ".mjs")) return default;
        var first = Start(node, file);
        foreach (var modifier in node.Modifiers() ?? [])
        {
            if (modifier.Kind is not (Kind.StaticKeyword or Kind.ExportKeyword or Kind.DefaultKeyword or Kind.Decorator)) break;
            first = ErrorRanges.SkipTrivia(file.SourceText, modifier.End);
        }
        var end = Math.Min(node.End, file.SourceText.Length);
        return first < end ? file.SourceText.AsMemory(first, end - first) : default;
    }

    private static string SourceText(Node node)
    {
        var file = GetSourceFileOfNode(node)!;
        var start = Start(node, file);
        return string.Join(' ', file.SourceText[start..Math.Max(start, Math.Min(node.End, file.SourceText.Length))].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private Type TypeAt(Node node) => checker.CarriedTypeAt(node);

    private TypeRef T(Type type)
    {
        if (types.TryGetValue(type, out var known))
            return known;
        if (Checker.IsKept(type))
            return types[type] = T(Checker.Stored(type));
        var text = checker.TypeToString(type);
        return types[type] = new(text.Length > 100 ? text[..97] + "..." : text, KindsOf(type, 0)) { Shape = new(() => storage.Of(type)) };
    }

    private Kinds KindsOf(Type type, int depth)
    {
        type = Checker.Stored(type);
        var flags = type.Flags;
        if ((flags & TypeFlags.Any) != 0) return Kinds.Any;
        if ((flags & TypeFlags.Unknown) != 0) return Kinds.Unknown;
        if ((flags & (TypeFlags.Undefined | TypeFlags.Void)) != 0) return Kinds.Undefined;
        if ((flags & TypeFlags.Null) != 0) return Kinds.Null;
        if ((flags & TypeFlags.Union) != 0) return type.Types().Aggregate(Kinds.None, (all, arm) => all | KindsOf(arm, depth));
        if ((flags & TypeFlags.StringLike) != 0) return Kinds.String;
        if ((flags & TypeFlags.NumberLike) != 0) return Kinds.Number;
        if ((flags & TypeFlags.BooleanLike) != 0) return Kinds.Boolean;
        if ((flags & TypeFlags.BigIntLike) != 0) return Kinds.BigInt;
        if ((flags & (TypeFlags.ESSymbol | TypeFlags.UniqueESSymbol)) != 0) return Kinds.Symbol;
        if (type.Symbol is { Name: "Provision" } token && IsLibrary(token)) return Kinds.Symbol;
        if ((flags & TypeFlags.Never) != 0) return Kinds.None;
        if (HilShapes.NonNullish(checker, type)) return Kinds.Held | (Kinds.Primitive & ~Kinds.Absent);
        if ((flags & TypeFlags.NonPrimitive) != 0) return Kinds.Held;
        if ((flags & TypeFlags.Intersection) != 0)
        {
            var parts = type.Types().Select(part => KindsOf(part, depth)).ToList();
            var primitive = parts.FirstOrDefault(static part => part != Kinds.None && (part & ~Kinds.Primitive) == 0);
            if (primitive == Kinds.None) return parts.Aggregate(Kinds.None, static (all, part) => all | part & ~Kinds.Unknown);
            // spec: CMP-HIL-004(1). T & {} excludes null and undefined
            // even when both still occur in the constraint of T.
            return (primitive & Kinds.Absent) != 0 && type.Types().Any(t => HilShapes.NonNullish(checker, t))
                ? primitive & ~Kinds.Absent : primitive;
        }
        if ((flags & TypeFlags.Object) != 0)
            return checker.IsArrayOrTupleType(type) ? Kinds.Array : checker.GetSignaturesOfType(type, SignatureKind.Call).Count + checker.GetSignaturesOfType(type, SignatureKind.Construct).Count > 0 ? Kinds.Function : Kinds.Object;
        return depth < 20 && checker.GetBaseConstraintOfType(type) is { } constraint && constraint != type ? KindsOf(constraint, depth + 1) : Kinds.Unknown;
    }

    // The declared symbol that a name in an expression means, imports followed.
    private Symbol? Named(Node identifier)
    {
        var symbol = checker.GetResolvedSymbol(identifier);
        // A script's lexical declarations shadow host names even where the checker
        // reports a conflict with an ambient declaration and resolves to that one.
        if ((symbol == null || checker.IsUnknownSymbol(symbol) || IsLibrary(symbol)) &&
            GetSourceFileOfNode(identifier) is { } file && !IsExternalModule(file) &&
            file.Locals()?.Get(identifier.Text) is { } local && (local.Flags & SymbolFlags.BlockScopedVariable) != 0)
            symbol = local;
        return symbol != null && !checker.IsUnknownSymbol(symbol) ? Inside(Declared(symbol), identifier) : null;
    }

    private Symbol? SymbolOf(Node node)
    {
        node = SkipParentheses(node);
        if (node.Kind == Kind.Identifier)
            return Named(node);
        var name = node.Kind == Kind.PropertyAccessExpression ? node.NameSlot! : node;
        return checker.GetSymbolAtLocationOf(name) is { } symbol && !checker.IsUnknownSymbol(symbol) ? Declared(symbol) : null;
    }

    // A name as it is written. The checker's own for `#x` says which class it is of, and for `[Symbol.iterator]` which symbol.
    private static string Written(Symbol symbol)
    {
        if (!symbol.Name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal))
            return symbol.Name;
        var parts = symbol.Name[InternalSymbolName.Prefix.Length..].Split('@');
        return parts switch
        {
            [_, var name] when name.StartsWith('#') => name,
            ["", var name, _] => $"[{name}]",
            _ => symbol.Name[InternalSymbolName.Prefix.Length..],
        };
    }

    private Symbol Declared(Symbol symbol)
    {
        // An import can share its name with a variable declared here, where it is only a type.
        if ((symbol.Flags & SymbolFlags.Alias) != 0 && (symbol.Flags & SymbolFlags.Value) == 0 && checker.ResolveAlias(symbol) is { } meant && !checker.IsUnknownSymbol(meant))
        {
            // `export { size } from "./a"` beside `interface size` is one name with two meanings, and the value is still the other file's.
            while ((meant.Flags & SymbolFlags.Alias) != 0 && (meant.Flags & SymbolFlags.Value) == 0 && checker.ResolveAlias(meant) is { } further && further != meant && !checker.IsUnknownSymbol(further)) meant = further;
            symbol = KeptBy(symbol, meant) ?? meant;
        }
        // A constant kept inside a module can share its name with an interface that the module exports.
        var exported = checker.GetExportSymbolOfSymbol(symbol);
        return (symbol.Flags & SymbolFlags.Value) != 0 && (exported.Flags & SymbolFlags.Value) == 0 ? symbol : exported;
    }

    // `export default size` gives what the variable holds at that statement, and no later value of it. So does `export default a.b`.
    private Symbol? KeptBy(Symbol import, Symbol meant)
    {
        if (!changed.Contains(checker.GetExportSymbolOfSymbol(meant)) && (meant.Flags & (SymbolFlags.Property | SymbolFlags.EnumMember | SymbolFlags.Method | SymbolFlags.Accessor)) == 0) return null;
        for (var at = import; at is not null && at != meant && (at.Flags & SymbolFlags.Alias) != 0; at = checker.GetImmediateAliasedSymbolOf(at))
            if (IsKept(at)) return at;
        return null;
    }

    private static bool IsKept(Symbol symbol) => Declarations(symbol) is [{ Kind: Kind.ExportAssignment, IsExportEquals: false }];

    private static IReadOnlyList<Node> Declarations(Symbol symbol) => symbol.Declarations ?? [];

    private bool IsOwn(Symbol symbol) => Declarations(symbol).Any(node => own.Contains(GetSourceFileOfNode(node)!));

    internal static bool IsLibraryFile(string name) => System.IO.Path.GetFileName(name) is var file && file.StartsWith("lib.", StringComparison.Ordinal) && file.EndsWith(".d.ts", StringComparison.Ordinal);

    // spec: TS-LINK-001(5). A module may itself publish a file named lib.ts.
    // A signature that the checker makes, as for a decorator, is in no file.
    private bool LibraryDeclaration(Node node) => FindAncestor(node, static one => one is SourceFile) is SourceFile file &&
        IsLibraryFile(file.FileName) && !own.Contains(file) && Project?.IsLinked(file) != true;

    private bool IsLibrary(Symbol symbol) => Declarations(symbol).Any(LibraryDeclaration);

    // `declare const x`: the program says that the runtime has it, and does not make it.
    private bool IsPromised(Symbol symbol) => symbol.ValueDeclaration is { } declared && (declared.Flags & NodeFlags.Ambient) != 0 && own.Contains(GetSourceFileOfNode(declared)!);

    // The package or module a name comes from, where its code is not part of the program.
    private string? PackageOf(Symbol? symbol, Node use)
    {
        if (symbol is not null && !IsOwn(symbol) && Declarations(symbol).FirstOrDefault() is { } declared)
        {
            var module = FindAncestor(declared, static node => node.Kind == Kind.ModuleDeclaration && node.NameSlot?.Kind == Kind.StringLiteral);
            if (module is not null)
                return module.NameSlot!.Text;
            var path = GetSourceFileOfNode(declared)!.FileName;
            var at = path.LastIndexOf("node_modules/", StringComparison.Ordinal);
            if (at >= 0)
            {
                var parts = path[(at + 13)..].Split('/');
                var name = parts[0].StartsWith('@') && parts.Length > 1 ? parts[0] + "/" + parts[1] : parts[0];
                return name.StartsWith("@types/", StringComparison.Ordinal) ? name[7..] : name;
            }
            if (ImportedFrom(use) is null)
                return path;
        }
        return ImportedFrom(use);
    }

    // The specifier that the name at the root of the expression was imported from, where it names nothing in the program.
    private string? ImportedFrom(Node use)
    {
        var root = SkipParentheses(use);
        while (root.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.CallExpression or Kind.NonNullExpression)
            root = SkipParentheses(root.ExpressionSlot!);
        if (root.Kind != Kind.Identifier || checker.GetSymbolAtLocationOf(root) is not { } symbol || Declarations(symbol).FirstOrDefault() is not { } declared)
            return null;
        var import = FindAncestor(declared, static node => node.Kind == Kind.ImportDeclaration);
        return import?.ModuleSpecifierSlot is { Text: { } text } specifier && checker.ModuleResolver?.Invoke(specifier) is var file && (file is null || !own.Contains(file)) ? text : null;
    }

    private string Unique(string name)
    {
        // A nested function already carries its owner's qualified name.
        if (Project?.Prefix is { } prefix && !name.StartsWith(prefix, StringComparison.Ordinal))
            name = prefix + name;
        var count = names[name] = names.GetValueOrDefault(name) + 1;
        return count == 1 ? name : $"{name}~{count}";
    }

    // ---- variables ---------------------------------------------------------------------------

    private Variable? VariableOf(Symbol symbol, TypeRef? bindingType = null)
    {
        if (Project?.Definition(symbol) is Operand.Named binding) return binding.Variable;
        if (variables.TryGetValue(symbol, out var known))
            return known;
        if (IsPromised(symbol))
            return null;
        if (IsKept(symbol) && own.Contains(GetSourceFileOfNode(Declarations(symbol)[0])!))
            return Given(Declarations(symbol)[0], functions[GetSourceFileOfNode(Declarations(symbol)[0])!]);
        // A function whose name gets another value is only what the name starts with. So is a class.
        if (changed.Contains(symbol) && (symbol.Flags & SymbolFlags.Function) != 0 && Body(symbol) is { Kind: Kind.FunctionDeclaration } first)
            return variables[symbol] = Apart(new(symbol.Name, VariableKind.Var, T(checker.GetTypeOfSymbol(symbol)), FunctionAround(first)) { IsCaptured = captured.Contains(symbol), Changes = true });
        if ((symbol.Flags & SymbolFlags.Class) != 0 && Declarations(symbol).FirstOrDefault(node => IsClassLike(node) && own.Contains(GetSourceFileOfNode(node)!)) is { } @class && (IsMadeAnew(@class) || changed.Contains(symbol)))
            return variables[symbol] = Apart(new(symbol.Name, changed.Contains(symbol) ? VariableKind.Let : VariableKind.Const, T(checker.GetTypeOfSymbol(symbol)), FunctionAround(@class)) { IsCaptured = captured.Contains(symbol), Changes = changed.Contains(symbol) || options.ExperimentalDecorators && Decorators(@class, @class).Any() });
        if ((symbol.Flags & SymbolFlags.Variable) == 0 || (symbol.ValueDeclaration ?? Declarations(symbol).FirstOrDefault()) is not { } declared || !own.Contains(GetSourceFileOfNode(declared)!))
            return null;
        var root = GetRootDeclaration(declared);
        var kind = root.Kind == Kind.Parameter ? VariableKind.Parameter : root.Parent?.Kind == Kind.CatchClause ? VariableKind.Catch :
            (GetCombinedNodeFlags(declared) & NodeFlags.BlockScoped) switch { 0 => VariableKind.Var, NodeFlags.Let => VariableKind.Let, _ => VariableKind.Const };
        var storage = bindingType ?? (HoldsMissing(symbol) is not Kinds.None and var missing ? OrMissing(T(TypeOf(symbol)), missing) : T(IterationItem(declared, TypeOf(symbol))));
        var lift = false;
        if (kind == VariableKind.Var && LocalRewrites != null && CanDeclareLet(symbol, root, out lift))
            kind = VariableKind.Let;
        // spec: CMP-HIL-005(4,9). A let has a typed slot even when it is only written once.
        if (bindingType is null && kind == VariableKind.Let && declared is { TypeSlot: null, InitializerSlot: { } initial } &&
            SkipParentheses(initial) is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken } choice &&
            IsLookup(choice.LeftSlot!) && TypeAt(choice.RightSlot!) is var fallback &&
            T(fallback).Only(Kinds.Absent) && ObservesCopy(declared, fallback))
            storage = WithDefault(choice, storage, observed: true);
        var made = new Variable(symbol.Name, kind, storage, FunctionAround(declared))
        {
            IsCaptured = captured.Contains(symbol),
            // spec: CMP-HIL-013(4). A client can write a namespace's
            // exported let, even if this unit only reads the initial value.
            Changes = lift || changed.Contains(symbol) || kind == VariableKind.Var && root.InitializerSlot is null || IsGivenAgain(symbol) ||
                kind is VariableKind.Let or VariableKind.Var && root.Parent?.Parent is
                    { Kind: Kind.VariableStatement, Parent.Kind: Kind.ModuleBlock } statement && HasSyntacticModifier(statement, ModifierFlags.Export),
            IsPerTurn = !lift && root.Parent is { Kind: Kind.VariableDeclarationList, Parent.Kind: Kind.ForStatement } && kind is VariableKind.Let,
        };
        if (lift) liftedLocals.Add(made);
        declaredAs[made] = symbol;
        return variables[symbol] = Apart(made);
    }

    // `function f(a, g = () => a) { var a }` has two variables a, for a parameter has an expression: g sees the first, and the
    // body has the second, which starts with the value of the first. TypeScript has one symbol for both. The body's is made
    // here, and leads back to it for its type.
    private readonly Dictionary<Symbol, Symbol> inner = [], outer = [];

    private Symbol Inside(Symbol symbol, Node use)
    {
        if (Declarations(symbol) is not { Count: > 1 } declared || (symbol.Flags & SymbolFlags.FunctionScopedVariable) == 0) return symbol;
        if (!inner.TryGetValue(symbol, out var made))
        {
            var function = declared.Select(GetRootDeclaration).FirstOrDefault(static root => root.Kind == Kind.Parameter)?.Parent;
            var others = declared.Where(static one => GetRootDeclaration(one).Kind == Kind.VariableDeclaration).ToList();
            made = inner[symbol] = function is null || others.Count == 0 || !function.Parameters().Any(HasExpression) ? symbol
                : new(symbol.Flags, symbol.Name) { Declarations = others, ValueDeclaration = others[0], Parent = symbol.Parent };
            if (made != symbol) outer[made] = symbol;
        }
        return made != symbol && FindAncestor(made.ValueDeclaration, static at => IsFunctionLikeDeclaration(at)) is { BodySlot: { } body } && FindAncestor(use, at => at == body) is not null ? made : symbol;
    }

    // Whether the default of a parameter names itself or a later one, which has no value yet: `(a = b, b)`.
    internal static bool UsesLater(Node function)
    {
        HashSet<string> later = [];
        return function.Parameters().Reverse().Any(parameter =>
        {
            if (parameter.NameSlot is { Kind: Kind.Identifier } name) later.Add(name.Text);
            return later.Count > 0 && HasExpression(parameter) && Mentions(parameter);
        });

        bool Mentions(Node node) => node.Kind == Kind.Identifier && later.Contains(node.Text) && node.Parent is { } parent && parent.NameSlot != node && IsUse(node, parent) || node.Children.Any(Mentions);
    }

    // Whether anything is worked out for a parameter: a default, or the key of a member it takes.
    private static bool HasExpression(Node parameter) => parameter.InitializerSlot is not null || parameter.PropertyNameSlot?.Kind == Kind.ComputedPropertyName ||
        parameter.NameSlot is { Kind: Kind.ObjectBindingPattern or Kind.ArrayBindingPattern } pattern && (pattern.ElementsList ?? []).Any(HasExpression);

    // Whether a `var` gives it a value more than once: it starts with that of a parameter, is declared again, or stands in a loop.
    private bool IsGivenAgain(Symbol symbol) => outer.ContainsKey(symbol) || inner.GetValueOrDefault(symbol, symbol) == symbol && Declarations(symbol).Where(static one => GetRootDeclaration(one) is { Kind: Kind.VariableDeclaration, Parent: { Kind: Kind.VariableDeclarationList } list } && (list.Flags & NodeFlags.BlockScoped) == 0).ToList() is { Count: > 0 } written &&
        (Declarations(symbol).Count > 1 || Around(written[0].Parent, static at => IsFunctionLikeDeclaration(at) || at.Kind is Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.WhileStatement or Kind.DoStatement or Kind.SourceFile) is { } holder && holder is not SourceFile && !IsFunctionLikeDeclaration(holder));

    private Type TypeOf(Symbol symbol) => checker.CarriedTypeOf(outer.GetValueOrDefault(symbol, symbol));

    // Two variables of one name in one function are told apart.
    private Variable Apart(Variable made)
    {
        var count = nameCounts[(made.Owner, made.Name)] = nameCounts.GetValueOrDefault((made.Owner, made.Name)) + 1;
        if (count > 1) made.Name = $"{made.Name}~{count}";
        return made;
    }

    // spec: TS-CLASSVALUE-011(50). A static block owns its bindings.
    // A nested class must keep that environment after the block exits.
    private static bool IsMadeAnew(Node @class) => Around(@class.Parent, static at => IsFunctionLikeDeclaration(at) || at.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(at, ModifierFlags.Static) ||
        at.Kind is Kind.ClassStaticBlockDeclaration or Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.WhileStatement or Kind.DoStatement) is not null;

    // The function whose code the node is in: a class's field and static code are functions of their own.
    private Function FunctionAround(Node node)
    {
        for (var at = node.Kind == Kind.Parameter ? node : Outward(node); at is not null; at = Outward(at))
        {
            if (at.Kind == Kind.Parameter && at.Parent is { } owner && IsFunctionLikeDeclaration(owner))
                return FunctionOf(owner);
            if (IsFunctionLikeDeclaration(at))
                return FunctionOf(at);
            if (at.Kind == Kind.PropertyDeclaration && at.Parent is { } @class && IsClassLike(@class))
                return MemberCode(@class, HasSyntacticModifier(at, ModifierFlags.Static));
            if (at.Kind == Kind.ClassStaticBlockDeclaration)
                return MemberCode(at.Parent!, true);
            if (at is SourceFile file)
                return functions[file];
        }
        return function;
    }

    private Operand.Named Use(Variable variable)
    {
        if (variable.Owner != function && variable.Owner.Kind != FunctionKind.Module)
        {
            variable.IsCaptured = true;
            // Each function between the variable and its use hands it on.
            for (var at = function; at is not null && at != variable.Owner; at = at.Within)
                if (!at.Captures.Contains(variable))
                    at.Captures.Add(variable);
        }
        else if (variable.Owner != function && !variable.IsCaptured)
            variable.IsCaptured = true;
        return new Operand.Named(variable);
    }

    // `this`, which an arrow has from the function around it.
    private Operand This(Node at)
    {
        var owner = Around(Outward(at), static node => IsFunctionLikeDeclaration(node) && node.Kind != Kind.ArrowFunction || node.Kind is Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration or Kind.SourceFile)!;
        if (owner is SourceFile file)
            // The body of a namespace is a function that is called without one.
            return FindAncestor(at, static node => node.Kind == Kind.ModuleDeclaration) is not null ? IsStrict(at) ? Operand.Undefined : Operand.Globals
                : modules[file].IsScript ? Operand.Globals : modules[file].IsCommonJs ? Operand.Exports : Operand.Undefined;
        var holder = IsFunctionLikeDeclaration(owner) ? FunctionOf(owner) : MemberCode(owner.Parent!, owner.Kind == Kind.ClassStaticBlockDeclaration || HasSyntacticModifier(owner, ModifierFlags.Static));
        if (!receivers.TryGetValue(holder, out var variable))
            receivers[holder] = variable = new("this", VariableKind.This, T(TypeAt(at)), holder);
        var receiver = Use(variable);
        // In a derived constructor even reading this may throw. It must
        // happen before evaluating a computed key or the right hand side.
        return holder is { Kind: FunctionKind.Constructor, Class.Base: not null }
            ? Emit(new Op(OpKind.Load) { Variable = variable, At = At(at) }, variable.Type) : receiver;
    }

    // ---- functions and classes ---------------------------------------------------------------

    private Function FunctionOf(Node node)
    {
        if (ImportedMember(node) is { } imported) return imported;
        if (functions.TryGetValue(node, out var known))
            return known;
        // A class makes the functions of all its members, this one among them.
        if (node.Parent is { } @class && IsClassLike(@class) && !classes.ContainsKey(@class))
        {
            ClassOf(@class);
            if (functions.TryGetValue(node, out known))
                return known;
        }
        var kind = node.Kind switch
        {
            Kind.ArrowFunction => FunctionKind.Arrow,
            Kind.MethodDeclaration => FunctionKind.Method,
            Kind.Constructor => FunctionKind.Constructor,
            Kind.GetAccessor => FunctionKind.Getter,
            Kind.SetAccessor => FunctionKind.Setter,
            _ => FunctionKind.Function,
        };
        var file = GetSourceFileOfNode(node)!;
        var made = functions[node] = new Function(nextFunction++, "", kind, file.FileName)
        {
            Source = SourceOf(node, file), IsAsync = HasSyntacticModifier(node, ModifierFlags.Async), IsGenerator = node.AsteriskTokenSlot is not null, At = At(node),
            Class = node.Parent is { } parent && IsClassLike(parent) ? ClassOf(parent) : null, Within = own.Contains(file) ? FunctionAround(node) : null,
            Called = CalledBy(node), IsStrict = IsStrict(node), IsDeclared = node.Kind == Kind.FunctionDeclaration, HasOwnName = node is { Kind: Kind.FunctionExpression, NameSlot: not null },
            Member = node is { NameSlot: { } name, Parent: { } owner } && IsClassLike(owner) ? MemberName(name) : null, IsStatic = node.Kind != Kind.FunctionDeclaration && HasSyntacticModifier(node, ModifierFlags.Static),
            SharesArguments = SharesArguments(node),
        };
        made.Name = Unique(NameOf(node, made.Within));
        if (checker.GetSignatureFromDeclarationOf(node) is { } signature)
        {
            made.Result = kind is FunctionKind.Constructor or FunctionKind.Setter ? TypeRef.Nothing : T(FreshArrow(node) != null && checker.DestinationResult(node) is { } result ? result : EmptyAtPlace(node, signature) ?? checker.GetReturnTypeOfSignature(signature));
            // spec: CMP-HIL-004(4). Keep the predicate on a supplied
            // callback. Its generic receiver may only know "x is S".
            if (node.TypeSlot?.Kind == Kind.TypePredicate && made.Result.Only(Kinds.Boolean) &&
                checker.GetTypePredicateOfSignature(signature) is
                    { Kind: TypePredicateKind.Identifier, ParameterIndex: var index, Type: { } promised })
                made.Result = made.Result with { Shape = new(() => new HilShapes.Predicate(index, storage.Of(promised), false)) };
        }
        // spec: CMP-HIL-010(4). A parameter returning just void can
        // discard the result. A union containing void can retain it.
        if (kind is FunctionKind.Arrow or FunctionKind.Function && made.Result.Only(Kinds.Undefined) &&
            node.Kind is Kind.ArrowFunction or Kind.FunctionExpression && SkipOuterParentheses(node).Parent is
                { Kind: Kind.CallExpression or Kind.NewExpression, ArgumentsList: { } arguments } &&
            arguments.Contains(SkipOuterParentheses(node)) &&
            checker.GetContextualTypeOf(node) is { } context &&
            checker.GetSignaturesOfType(context, SignatureKind.Call) is [var callback] &&
            (checker.GetReturnTypeOfSignature(callback).Flags & TypeFlags.Void) != 0)
            made.IsVoidArgument = true;
        if (node.BodySlot is not null && own.Contains(file))
        {
            modules[file].Functions.Add(made);
            pending.Enqueue((node, made, () => FunctionBody(node)));
        }
        return made;
    }

    private bool SharesArguments(Node function) => function.Kind != Kind.ArrowFunction && function.Parameters() is { Count: > 0 } simple &&
        simple.All(static parameter => parameter is { NameSlot.Kind: Kind.Identifier, InitializerSlot: null, DotDotDotTokenSlot: null }) && !IsStrict(function);

    private string NameOf(Node node, Function? within)
    {
        var member = node.NameSlot is { } name ? MemberName(name) ?? "[computed]" : null;
        if (node.Parent is { } parent && IsClassLike(parent))
            return $"{ClassOf(parent).Name}.{(node.Kind == Kind.Constructor ? "new" : node.Kind == Kind.GetAccessor ? "get " + member : node.Kind == Kind.SetAccessor ? "set " + member : member)}";
        var isInner = within is not null && within.Kind != FunctionKind.Module;
        if (member is not null)
            return isInner ? $"{within!.Name}/{member}" : member;
        var (called, isNamed) = SkipOuter(node).Parent switch
        {
            { Kind: Kind.VariableDeclaration or Kind.PropertyAssignment or Kind.PropertyDeclaration, NameSlot: { Kind: Kind.Identifier or Kind.PrivateIdentifier or Kind.StringLiteral } given } => (given.Text, true),
            { Kind: Kind.CallExpression or Kind.NewExpression, ExpressionSlot: { } callee } => (Last(callee), false),
            { Kind: Kind.JsxExpression, Parent: { Kind: Kind.JsxAttribute, NameSlot: { } attribute } } => (attribute.Text, false),
            { Kind: Kind.ReturnStatement or Kind.ArrowFunction } => ("returned", false),
            _ => ("inner", false),
        };
        return isInner || !isNamed && within is not null ? $"{within!.Name}/{called}" : called;

        static string Last(Node callee) => callee.Kind == Kind.PropertyAccessExpression ? callee.NameSlot!.Text : callee.Kind == Kind.Identifier ? callee.Text : "call";
    }

    private static Node SkipOuter(Node node)
    {
        while (node.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AsExpression or Kind.SatisfiesExpression or Kind.NonNullExpression } outer)
            node = outer;
        return node;
    }

    private void FunctionBody(Node node)
    {
        List<Action> prologue = [], fields = [];
        var isEarly = UsesLater(node);
        function.Length = node.Parameters().Where(static parameter => parameter.NameSlot is not { Kind: Kind.Identifier, Text: "this" }).TakeWhile(static parameter => parameter.InitializerSlot is null && parameter.DotDotDotTokenSlot is null).Count();
        foreach (var parameter in node.Parameters())
        {
            if (parameter.NameSlot is { Kind: Kind.Identifier, Text: "this" })
                continue;
            if (parameter is { TypeSlot: { } annotation, InitializerSlot: { } fallback })
                CheckClassView(fallback, TypeAt(fallback), checker.GetTypeFromTypeNode(annotation));
            // A parameter that is also a field has two symbols, and the function's own is the parameter's.
            if (!isEarly && parameter.NameSlot is { Kind: Kind.Identifier } && (node.Locals()?.Get(parameter.NameSlot.Text) ?? parameter.Symbol()) is { } symbol && VariableOf(Declared(symbol)) is { } variable)
            {
                function.Parameters.Add(variable);
                if (parameter.DotDotDotTokenSlot is not null)
                    variable.IsRest = true;
                if (parameter.InitializerSlot is { } initial)
                    prologue.Add(() => Store(variable, Default(new Operand.Named(variable), initial, variable.Type), parameter));
                if (node.Kind == Kind.Constructor && HasSyntacticModifier(parameter, ModifierFlags.ParameterPropertyModifier))
                    fields.Add(() => Emit(new Op(OpKind.Write) { Operands = [Itself(node), ValueOf(variable, parameter)], Name = symbol.Name, Detail = options.UseDefineForClassFields == false ? "first" : "define", At = At(parameter) }));
            }
            else
            {
                // A pattern names its bindings. Its argument slot has no written name.
                var taken = new Variable("", VariableKind.Parameter, T(TypeAt(parameter)), function)
                    { Name = $"argument {function.Parameters.Count + 1}", IsRest = parameter.DotDotDotTokenSlot is not null };
                function.Parameters.Add(taken);
                prologue.Add(() =>
                {
                    Operand given = new Operand.Named(taken);
                    if (parameter.InitializerSlot is { } initial)
                        given = Default(given, initial, taken.Type);
                    Bind(parameter.NameSlot!, given, TypeAt(parameter.NameSlot!));
                });
            }
        }
        foreach (var step in prologue)
            step();
        // What a `var` of the body starts with, where it has the name of a parameter and is another variable.
        foreach (var name in node.Parameters().Any(HasExpression) ? node.Parameters().SelectMany(static parameter => Names(parameter.NameSlot!)) : [])
            if (name.Parent!.Symbol() is { } symbol && Declared(symbol) is var taken && Inside(taken, node.BodySlot!) is var own && own != taken && VariableOf(own) is { } starts)
                Store(starts, ValueOf(VariableOf(taken)!, name), name);
        function.ParameterSteps = ops.Count;
        if (node.BodySlot is not { } body)
            return;
        if (node.Kind == Kind.Constructor && ClassOf(node.Parent!).CallsFields)
            fields.Add(() => Emit(new Op(OpKind.Call) { Operands = [Itself(node)], Target = new Target.One(MemberCode(node.Parent!, false)), At = At(node) }));
        // Parameters that are fields get their values when there is an object: at once, or after `super(...)`.
        void Fill() => fields.ForEach(static step => step());
        super = fields.Count == 0 || Extended(node.Parent!) is null ? null : Super(body.Statements());
        filled = Fill;
        if (super is null) Fill();
        if (body.Kind == Kind.Block)
            Statements(body.Statements());
        else
        {
            var value = Value(body);
            // spec: CMP-HIL-005(1,7,10). The array consumes only truth.
            // Test after any short circuit and before fitting the result.
            if (PredicateRead(node) && Program.Walk(ops).Any(op => op.Detail == OrAbsent))
            {
                function.Result = TypeRef.Boolean;
                value = Emit(new Op(OpKind.Truth) { Operands = [value], From = value.TypeOf, At = At(body) }, TypeRef.Boolean);
            }
            else value = Placed(body, value, ReturnTypeOf(node));
            Emit(new Op(OpKind.Return) { Operands = [value], At = At(body) });
        }
        // spec: CMP-HIL-007(5). A derived receiver is initialized once.
        // Two arms of a branch can each do that, but two calls in
        // sequence cannot both initialize the same instance.
        if (Project != null && node.Kind == Kind.Constructor && Extended(node.Parent!) != null &&
            (AfterBaseCalls(ops, ReceiverState.Pending) is ReceiverState.Pending or ReceiverState.Unknown ||
                node.Parent!.TypeParameters().Count > 0 && Super(body.Statements()) == null))
            throw new SourceRefusal(node, "Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.");
    }

    private enum ReceiverState { Pending, Ready, Stopped, Unknown }

    private static ReceiverState AfterBaseCalls(IReadOnlyList<Op> steps, ReceiverState state)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var step in steps)
        {
            if (state is ReceiverState.Stopped or ReceiverState.Unknown) break;
            if (step.Kind == OpKind.Throw) return ReceiverState.Stopped;
            if (step.Kind == OpKind.Return) return state == ReceiverState.Ready ? ReceiverState.Stopped : ReceiverState.Unknown;
            if (step.Kind == OpKind.CallSuper)
                state = state == ReceiverState.Pending ? ReceiverState.Ready : ReceiverState.Unknown;
            if (step.Regions.Count == 0) continue;
            if (step.Kind == OpKind.If)
            {
                var yes = AfterBaseCalls(step.Regions[0].Body, state);
                var no = step.Regions.Count == 1 ? state : AfterBaseCalls(step.Regions[1].Body, state);
                state = Join(yes, no);
                continue;
            }
            var before = state;
            foreach (var region in step.Regions)
            {
                // A catch or finally can run before the base returns.
                // A loop can skip its body, or run it more than once.
                var handler = region.Role is "catch" or "finally";
                if ((handler || step.Kind is OpKind.Loop or OpKind.ForEach or OpKind.Switch or OpKind.Label) &&
                    Program.Walk(region.Body).Any(static op => op.Kind == OpKind.CallSuper))
                    return ReceiverState.Unknown;
                var next = AfterBaseCalls(region.Body, handler ? before : state);
                if (region.Role == "finally")
                {
                    if (next is ReceiverState.Unknown) return next;
                }
                else if (region.Role == "catch" || step.Kind is OpKind.Loop or OpKind.ForEach or OpKind.Switch or OpKind.Label)
                    state = Join(state, next);
                else state = next;
            }
        }
        return state;

        static ReceiverState Join(ReceiverState left, ReceiverState right) =>
            left == right || right == ReceiverState.Stopped ? left :
            left == ReceiverState.Stopped ? right : ReceiverState.Unknown;
    }

    // `this` in a constructor, whose type nothing that is written there has.
    private Operand.Named Itself(Node constructor)
    {
        if (!receivers.TryGetValue(function, out var variable))
            receivers[function] = variable = new("this", VariableKind.This, constructor.Parent!.Symbol() is { } @class ? T(checker.GetDeclaredTypeOfSymbol(@class)) : new("any", Kinds.Any), function);
        return Use(variable);
    }

    // The statement of a constructor that calls `super`, and what comes right after it.
    private Node? super;
    private Action? filled;
    private static Node? Super(IReadOnlyList<Node> statements) => statements.Select(static one => one switch
    {
        { Kind: Kind.ExpressionStatement, ExpressionSlot: { } said } when SkipParentheses(said) is { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.SuperKeyword } => one,
        { Kind: Kind.TryStatement } => Super((one.BodySlot ?? one.Children[0]).Statements()),
        _ => null,
    }).FirstOrDefault(static one => one is not null);

    // What a `return` of the function has to be: what its task gives, in an async function.
    private Type? ReturnTypeOf(Node node)
    {
        if (node.TypeSlot is null || node.AsteriskTokenSlot is not null || node.Kind == Kind.Constructor || checker.GetSignatureFromDeclarationOf(node) is not { } signature)
            return null;
        var type = checker.GetReturnTypeOfSignature(signature);
        return HasSyntacticModifier(node, ModifierFlags.Async) ? checker.GetAwaitedType(type) : type;
    }

    // A spread in an earlier file can force a nominal shape before the
    // declaring file is lowered. Reserve the same name for both visits.
    private readonly Dictionary<Node, string> classNames = [];

    // spec: CMP-TOKEN-004(3), CMP-HIL-022(4). Nominal class identity
    // includes the declaring file. Reserve a unique HIL name within
    // that file so an unrelated class cannot rename an exported type.
    private string ReserveClassName(SourceFile file, string name) =>
        Unique(Project?.Link != null && own.Contains(file) ? file.FileName + "/" + name : name);

    private string? ClassName(Symbol symbol)
    {
        foreach (var node in symbol.Declarations ?? [])
        {
            if (classes.TryGetValue(node, out var known)) return known.Name;
            if (node is { Kind: Kind.ClassDeclaration, Parent: SourceFile file, NameSlot: { } name } && own.Contains(file))
                return classNames.TryGetValue(node, out var reserved) ? reserved : classNames[node] = ReserveClassName(file, name.Text);
        }
        return null;
    }

    private Class ClassOf(Node node)
    {
        if (Project?.Link != null && node.Symbol() is { } linked && Project.Definition(linked) is Operand.Made existing) return existing.Class;
        if (classes.TryGetValue(node, out var known))
            return known;
        var file = GetSourceFileOfNode(node)!;
        var name = node.NameSlot?.Text ?? (SkipOuter(node).Parent is { Kind: Kind.VariableDeclaration, NameSlot: { Kind: Kind.Identifier } given } ? given.Text : $"unnamed {At(node).Line}");
        var made = classes[node] = new(classNames.TryGetValue(node, out var reserved) ? reserved : ReserveClassName(file, name), file.FileName) { Source = SourceOf(node, file), Called = CalledBy(node) ?? "", BaseText = Extended(node) is { } extends ? SourceText(extends) : null, IsMadeAnew = IsMadeAnew(node), Decorators = RulesOf(node),
            CallsFields = options.UseDefineForClassFields == false && ParameterFields(node).Any() && HasCode(node, false) };
        if (!own.Contains(file))
            return made;
        modules[file].Classes.Add(made);
        if (made.BaseText != null && node.TypeParameters().Count > 0 && node.Symbol() is { } generic)
            made.Own = T(checker.GetDeclaredTypeOfSymbol(generic));
        // Preserve TypeScript visibility for output without changing JS property semantics.
        foreach (var member in ParameterFields(node).Concat(node.Members()))
            if (HasSyntacticModifier(member, ModifierFlags.Private | ModifierFlags.Protected) &&
                !HasSyntacticModifier(member, ModifierFlags.Static) && member.NameSlot is { } key &&
                MemberName(key) is { } hidden)
                made.NonPublicMembers.Add(hidden);
        // They are the first of its fields.
        foreach (var parameter in ParameterFields(node))
            made.Fields.Add(new(parameter.NameSlot!.Text, T(TypeAt(parameter)), false, HasSyntacticModifier(parameter, ModifierFlags.Readonly)));
        foreach (var member in node.Members())
        {
            var isStatic = HasSyntacticModifier(member, ModifierFlags.Static);
            if (member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Ambient))
                made.Fields.Add(new(MemberName(member.NameSlot!) ?? "[computed]", T(TypeAt(member)), isStatic, HasSyntacticModifier(member, ModifierFlags.Readonly))
                {
                    IsAccessor = HasSyntacticModifier(member, ModifierFlags.Accessor),
                    IsAbstract = HasSyntacticModifier(member, ModifierFlags.Abstract),
                    After = made.Functions.Count,
                });
            else if (IsFunctionLikeDeclaration(member) && member.BodySlot is not null)
                made.Functions.Add(FunctionOf(member));
            // spec: TS-CLASS-008(1), TS-CLASS-010(5)
            else if (member.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor &&
                HasSyntacticModifier(member, ModifierFlags.Abstract) && !isStatic)
            {
                var signature = FunctionOf(member);
                foreach (var argument in member.Parameters())
                    if (argument.NameSlot is not { Kind: Kind.Identifier, Text: "this" })
                        signature.Parameters.Add(new(argument.NameSlot?.Text ?? "", VariableKind.Parameter, T(TypeAt(argument)), signature)
                            { IsRest = argument.DotDotDotTokenSlot is not null });
                made.AbstractMembers.Add(signature);
            }
        }
        return made;
    }

    // The code of a class's fields, which runs for each object, or of its static members, which runs once.
    private readonly Dictionary<(Node, bool), Function> memberCode = [];
    private readonly Dictionary<Node, Operand.MemberKey> keysOf = [];

    // `constructor(public x: number)`
    private static IEnumerable<Node> ParameterFields(Node @class) => (Constructor(@class)?.Parameters() ?? []).Where(static parameter => HasSyntacticModifier(parameter, ModifierFlags.ParameterPropertyModifier));

    // Whether the member is made when the object or the class is. Where `useDefineForClassFields` is off, one without a value is not.
    private bool IsMade(Node member) => member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Ambient | ModifierFlags.Abstract) &&
        (options.UseDefineForClassFields != false || member.InitializerSlot is not null || member.NameSlot!.Kind == Kind.PrivateIdentifier || HasSyntacticModifier(member, ModifierFlags.Accessor));

    private bool HasCode(Node @class, bool isStatic) => !isStatic && options.UseDefineForClassFields != false && ParameterFields(@class).Any() ||
        @class.Members().Any(member => member.Kind == Kind.ClassStaticBlockDeclaration ? isStatic : IsMade(member) && HasSyntacticModifier(member, ModifierFlags.Static) == isStatic);

    private Function MemberCode(Node @class, bool isStatic)
    {
        if (memberCode.TryGetValue((@class, isStatic), out var known))
            return known;
        var description = ClassOf(@class);
        var file = GetSourceFileOfNode(@class)!;
        var made = memberCode[(@class, isStatic)] = new(nextFunction++, $"{description.Name}.{(isStatic ? "static" : "fields")}", isStatic ? FunctionKind.Static : FunctionKind.Fields, file.FileName) { Class = description, At = At(@class), Within = FunctionAround(@class), IsStatic = isStatic };
        modules[file].Functions.Add(made);
        pending.Enqueue((@class, made, () =>
        {
            foreach (var parameter in isStatic || options.UseDefineForClassFields == false ? [] : ParameterFields(@class))
                Emit(new Op(OpKind.Write) { Operands = [ReceiverOf(made, @class), Operand.Undefined], Name = parameter.NameSlot!.Text, Detail = "define", At = At(parameter) });
            foreach (var member in @class.Members())
            {
                if (member.Kind == Kind.ClassStaticBlockDeclaration && isStatic)
                    Statements(member.BodySlot!.Statements());
                if (!IsMade(member) || HasSyntacticModifier(member, ModifierFlags.Static) != isStatic)
                    continue;
                var value = member.InitializerSlot is { } initial ? Placed(initial, Value(initial), TypeAt(member)) : Operand.Undefined;
                var receiver = ReceiverOf(made, @class);
                var how = HasSyntacticModifier(member, ModifierFlags.Accessor) ? "behind" : options.UseDefineForClassFields != false || member.NameSlot!.Kind == Kind.PrivateIdentifier ? "define" : "first";
                if (KeyPlace(member) is { } key)
                    Emit(new Op(OpKind.WriteAt) { Operands = [receiver, key, value], Detail = how, At = At(member) });
                else
                    Emit(new Op(OpKind.Write) { Operands = [receiver, value], Name = MemberName(member.NameSlot!), Class = PrivateTo(member.NameSlot!), Detail = how, At = At(member) });
            }
        }));
        return made;
    }

    // Which of the keys that its class works out is this member's. Its code can be read before its class is, where another file uses it.
    private Operand.MemberKey? KeyPlace(Node member) => member.NameSlot is { } name && IsWorkedOut(name)
        ? new(ClassOf(member.Parent!), member.Parent!.Members().TakeWhile(other => other != member).Count(other => other.NameSlot is { } before && IsWorkedOut(before)) + 1) : null;

    private Operand.Named ReceiverOf(Function code, Node @class)
    {
        if (!receivers.TryGetValue(code, out var variable))
            receivers[code] = variable = new("this", VariableKind.This, T(TypeAt(@class)), code);
        return new Operand.Named(variable);
    }

    // A class and what its decorators make of it (HilBuilder.Decorators.cs). By the standard they are worked out with the
    // rest of the class: its own first, then what it extends, and then for each member its decorators and its key. All of
    // them are called once the class is there, and its static members run after that.
    private Operand MakeClass(Node node)
    {
        var made = ClassOf(node);
        if (HasCode(node, false))
            MemberCode(node, false);
        var hasStatic = HasCode(node, true);
        var isStandard = made.Decorators == DecoratorRules.Standard;
        Dictionary<Node, List<Part>> decorators = [];
        if (isStandard) decorators[node] = Decorating(node, node);
        if (Extended(node) is { } extends) made.Base = Value(extends);
        List<Operand> keys = [];
        foreach (var member in node.Members())
        {
            if (isStandard) decorators[member] = Decorating(member, node);
            // The key of a field is worked out when the class is made, and not for each object.
            if (member.NameSlot is { } name && KeyOf(name).Key is { } key)
            {
                keys.Add(key);
                keysOf[member] = KeyPlace(member)!;
                if (functions.TryGetValue(member, out var code)) (code.Key, code.Member) = (keysOf[member], null);
                else if (member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Ambient)) made.Fields[ParameterFields(node).Count() + node.Members().TakeWhile(other => other != member).Count(static other => other.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(other, ModifierFlags.Ambient))].Key = keysOf[member];
            }
        }
        var named = node.NameSlot is not null && node.Symbol() is { } symbol && (made.IsMadeAnew || changed.Contains(Declared(symbol))) ? VariableOf(Declared(symbol)) : null;
        // The static members can use the class by its name, and see what the standard's decorators made of it.
        var isLater = hasStatic && (isStandard || named is not null);
        var op = new Op(OpKind.Class) { Class = made, Operands = [.. made.Base is { } @base ? new[] { @base } : [], .. keys], Target = hasStatic && !isLater ? new Target.One(MemberCode(node, true)) : null, At = At(node) };
        Operand value = new Operand.Made(made);
        if (made.IsMadeAnew) value = Emit(op, T(TypeAt(node)));
        else Emit(op);
        // Its own members mean this one by its name, and so does what follows a declaration.
        void Name(Operand meant)
        {
            if (named is not null) Store(named, meant, node);
        }
        if (named is not null) Emit(new Op(OpKind.Declare) { Variable = named, At = At(node) });
        void RunStatic()
        {
            if (isLater) Emit(new Op(OpKind.Call) { Operands = [value], Target = new Target.One(MemberCode(node, true)), At = At(node) });
        }
        if (!isStandard)
        {
            Name(value);
            RunStatic();
        }
        if (made.Decorators is not null)
        {
            var decorated = Decorate(node, made, value, decorators);
            if (!isStandard && decorated != value) Name(decorated);
            value = decorated;
        }
        if (isStandard)
        {
            Name(value);
            RunStatic();
        }
        return value;
    }

    // The class that a private name is of: the nearest around it that has it.
    private Class? PrivateTo(Node name) => name.Kind == Kind.PrivateIdentifier && FindAncestor(name, at => IsClassLike(at) && at.Members().Any(member => member.NameSlot is { Kind: Kind.PrivateIdentifier } own && own.Text == name.Text)) is { } @class ? ClassOf(@class) : name.Kind == Kind.PrivateIdentifier ? script?.Private?.GetValueOrDefault(name.Text) : null;

    // The name of a member, where it is known: a constant key's text, or a symbol's.
    private string? MemberName(Node name)
    {
        if (name.Kind != Kind.ComputedPropertyName)
            return name.Kind == Kind.PrivateIdentifier || IsName(name.Text) ? name.Text : null;
        var key = SkipParentheses(name.ExpressionSlot!);
        if (key.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral)
            return IsName(key.Text) ? key.Text : null;
        return TypeAt(key) is LiteralType { Value: string or double } literal ? Convert.ToString(literal.Value, System.Globalization.CultureInfo.InvariantCulture) is { } text && IsName(text) ? text : null
            // Of the symbols only those of the library are known by a name.
            : (TypeAt(key).Flags & TypeFlags.UniqueESSymbol) != 0 && SourceText(key) is var written && written.StartsWith("Symbol.", StringComparison.Ordinal) ? $"[{written}]" : null;
    }

    // The same name as a value: a text, or `Symbol.iterator`.
    private static Operand NameAsKey(string name) => name.StartsWith('[') ? new Operand.Outside(name[1..^1]) : new Operand.Constant(Quoted(name), Kinds.String);

    // ---- emitting ----------------------------------------------------------------------------

    // A region's operations are emitted before the operation that owns it.
    // A walk of the finished tree cannot recover this order.
    internal HilRecording? Recording { get; init; }

    private Op Emit(Op op)
    {
        // An accessor can stand behind any member, whatever a type says: one of an object literal, of `Object.defineProperty`,
        // or of another object that has been given for this one. Only arrays and texts have none, nor do names that begin
        // with # unless their class says so.
        if (op is { Kind: OpKind.Read or OpKind.ReadAt or OpKind.Write or OpKind.WriteAt, IsOpen: false, Detail: not ("define" or "behind") } && op.Operands[0] is not (Operand.Outside or Operand.Whole) and var owner && !owner.TypeOf.Only(Kinds.Primitive | Kinds.Array) && op.Name?.StartsWith('#') != true)
            op.Relies |= Relies.PlainMember;
        if (Writes.IsEvent(op) && op.Kind != OpKind.ForEach)
            past = new([op], past);
        ops.Add(op);
        Recording?.Emitted.Add((function, op));
        return op;
    }

    private Operand.Temp Emit(Op op, TypeRef type)
    {
        op.Result = new(++temps, type);
        Emit(op);
        return op.Result;
    }

    private Operand.Temp Unsupported(Node node, string what, params Operand[] operands) =>
        Emit(new Op(OpKind.Unsupported) { Name = what, Operands = operands, IsOpen = true, At = At(node) }, T(TypeAt(node)));

    // Runs the code into a region of its own.
    private Region In(string role, Action body, Operand? test = null)
    {
        var (outer, before) = (ops, narrowed);
        (ops, narrowed) = ([], new(narrowed));
        body();
        var region = new Region(role, ops, test);
        (ops, narrowed) = (outer, before);
        return region;
    }

    private Region Gives(string role, Func<Operand> value, Place at)
    {
        return In(role, () =>
        {
            var given = value();
            if (!Verifier.Ends(ops))
                Emit(new Op(OpKind.Give) { Operands = [given], At = at });
        });
    }

    private Operand.Temp Choose(Operand test, Func<Operand> then, Func<Operand> @else, TypeRef type, Node at)
    {
        var place = At(at);
        var regions = Paths(false, () => Gives("then", then, place), () => Gives("else", @else, place));
        return Emit(new Op(OpKind.If) { Operands = [test], Regions = regions, At = place }, type);
    }

    private void Store(Variable variable, Operand value, Node at, Operand? binding = null)
    {
        Use(variable);
        Emit(new Op(OpKind.Store) { Variable = variable, Operands = [value], Held = binding, At = At(at) });
        tests[variable.Name] = past;
    }

    private Operand ValueOf(Variable variable, Node at)
    {
        var named = Use(variable);
        return variable.Changes ? Emit(new Op(OpKind.Load) { Variable = variable, At = At(at) }, variable.Type) : named;
    }

    // Works out a value that nobody uses. A name on its own is still read: before its variable or class is there, that throws.
    private void Dropped(Node node)
    {
        if (SkipParentheses(node) is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.CommaToken } both)
        {
            Dropped(both.LeftSlot!);
            Dropped(both.RightSlot!);
            return;
        }
        var value = Value(node);
        // spec: CMP-HIL-013(4). Even an unused namespace read observes
        // the initialization state of the exported binding.
        var read = SkipParentheses(node);
        if (read.Kind != Kind.Identifier &&
            !(read.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression && IsQualified(read))) return;
        if (value is Operand.Named { Variable: { Kind: VariableKind.Let or VariableKind.Const, Changes: false } variable }) Emit(new Op(OpKind.Load) { Variable = variable, At = At(node) }, variable.Type);
        else if (value is Operand.Made) Emit(new Op(OpKind.Unary) { Name = "there", Operands = [value], At = At(node) }, value.TypeOf);
    }

    // What the value is where it was undefined.
    private Operand.Temp Default(Operand given, Node initial, TypeRef type)
    {
        // spec: CMP-HIL-006(12). A default is another source of the binding.
        if (initial.Parent is { Kind: Kind.BindingElement or Kind.Parameter, NameSlot: { Kind: Kind.Identifier } name } binding &&
            binding.Symbol() is { } symbol)
            CheckViews(initial, TypeAt(name), Owned(initial) == Caldril.Shapes.Ownership.Shared,
                OnlyReads(binding, Declared(symbol), name.Text, FindAncestor(binding, IsFunctionLikeDeclaration) ?? GetSourceFileOfNode(binding)));
        var missing = Emit(new Op(OpKind.Missing) { Operands = [given], At = At(initial) }, TypeRef.Boolean);
        return Choose(missing, () => Value(initial), () => given, type, initial);
    }
}
