using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

// What a module asks of others and what it gives them, and the objects that enums, namespaces and modules are.
internal sealed partial class HilBuilder
{
    // The names that an import brings and that something uses as a value.
    private readonly HashSet<Symbol> usedImports = [];
    private readonly Dictionary<Symbol, Space> spaces = [];
    // What `export default 1` gives, which has no name of its own.
    private readonly Dictionary<Node, Variable> givens = [];

    private void Links(SourceFile file, Module module)
    {
        // An expression may already refer to a request. Revisit those same
        // records in declaration order, including side-effect imports.
        module.Requests.RemoveAll(static request => request.Phase != null || request.Attributes != null);
        if (module.IsScript) Shared(file, module);
        foreach (var statement in file.Statements())
            switch (statement.Kind)
            {
                case Kind.ImportDeclaration:
                    if (statement.ImportClauseSlot is not { } clause || !clause.IsTypeOnly && (options.VerbatimModuleSyntax == true || file.Format != JavaScriptFormat.Unsaid || Bound(clause).Any(IsUsed)))
                        Ask(module, statement.ModuleSpecifierSlot!);
                    break;
                case Kind.ImportEqualsDeclaration when !statement.IsTypeOnly:
                    var isGiven = HasSyntacticModifier(statement, ModifierFlags.Export);
                    if (statement.ModuleSpecifierSlot is { Kind: Kind.ExternalModuleReference } outside && (isGiven || IsUsed(statement)))
                        Ask(module, outside.ExpressionSlot ?? outside.Children[0]);
                    if (isGiven) Give(module.Exports, module, statement.NameSlot!.Text, statement.Symbol());
                    break;
                case Kind.ExportDeclaration when !statement.IsTypeOnly: Handed(statement, module); break;
                case Kind.ExportAssignment:
                    if (FactoryExport(statement)) break;
                    module.Exports.Add(new(statement.IsExportEquals ? "=" : "default", new Operand.Named(Given(statement, functions[file]))));
                    break;
                default: Declares(statement, module.Exports, module); break;
            }
    }

    // `export { a as b }`, with or without another module that it is from.
    private void Handed(Node statement, Module module)
    {
        var specifier = statement.ModuleSpecifierSlot;
        if (statement.ExportClauseSlot is not { } clause)
        {
            module.Exports.Add(new("*", null, Ask(module, specifier!)));
            return;
        }
        if (clause.Kind == Kind.NamespaceExport)
        {
            module.Exports.Add(new((clause.NameSlot ?? clause.Children[0]).Text, null, Ask(module, specifier!), "*"));
            return;
        }
        foreach (var one in clause.ElementsList ?? [])
        {
            var (name, of) = (one.NameSlot!.Text, (one.PropertyNameSlot ?? one.NameSlot).Text);
            if (one.IsTypeOnly || one.Symbol() is not { } symbol || !IsValue(symbol)) continue;
            if (specifier is not null) module.Exports.Add(new(name, null, Ask(module, specifier), of));
            else Give(module.Exports, module, name, checker.GetImmediateAliasedSymbolOf(symbol));
        }
    }

    // What a declaration that says `export` gives.
    private void Declares(Node statement, List<Export> exports, Module module)
    {
        if (!HasSyntacticModifier(statement, ModifierFlags.Export) || HasSyntacticModifier(statement, ModifierFlags.Ambient)) return;
        if (statement.Kind == Kind.VariableStatement)
            foreach (var name in (statement.DeclarationListSlot!.DeclarationsList ?? []).SelectMany(static one => Names(one.NameSlot!)))
                Give(exports, module, name.Text, name.Parent!.Symbol());
        else if (statement.Kind is Kind.FunctionDeclaration or Kind.ClassDeclaration or Kind.EnumDeclaration or Kind.ModuleDeclaration && statement.Symbol() is { } symbol && IsValue(symbol) && (statement.Kind != Kind.FunctionDeclaration || statement.BodySlot is not null))
            Give(exports, module, HasSyntacticModifier(statement, ModifierFlags.Default) ? "default" : statement.NameSlot!.Text, symbol);
    }

    private static IEnumerable<Node> Names(Node pattern) => pattern.Kind == Kind.Identifier ? [pattern] : (pattern.ElementsList ?? []).Where(static element => element.NameSlot is not null).SelectMany(static element => Names(element.NameSlot!));

    private void Give(List<Export> exports, Module module, string name, Symbol? symbol)
    {
        // A name that an import brought is the other module's, and is seen there.
        if (symbol is not null && Declarations(symbol).FirstOrDefault(static node => node.Kind is Kind.ImportSpecifier or Kind.ImportClause or Kind.NamespaceImport) is { } import &&
            FindAncestor(import, static node => node.Kind == Kind.ImportDeclaration) is { ModuleSpecifierSlot: { } specifier } && IsValue(symbol))
        {
            var of = import.Kind switch { Kind.ImportSpecifier => (import.PropertyNameSlot ?? import.NameSlot!).Text, Kind.ImportClause => "default", _ => "*" };
            exports.Add(new(name, null, Ask(module, specifier), of));
            return;
        }
        if (symbol is null || exports.Exists(one => one.Name == name)) return;
        var meant = Declared(symbol);
        exports.Add(new(name, ValueOf(meant)));
    }

    private Operand? ValueOf(Symbol meant) => Code(meant) ?? (VariableOf(meant) is { } variable ? new Operand.Named(variable) : SpaceOf(meant) is { } space ? new Operand.Whole(space) : IsPromised(meant) ? new Operand.Outside(meant.Name) : null);

    // What a script has at its top is there for every other. A `var` in a block of it is at the top too.
    private void Shared(SourceFile file, Module module)
    {
        foreach (var (name, symbol) in file.Locals()?.All() ?? [])
            // `var name` where the runtime has that name is one with it.
            if ((symbol.Flags & SymbolFlags.Value) != 0 && Declared(symbol) is var meant && !IsPromised(symbol))
                module.Globals.Add(new(name, ValueOf(meant) ?? new Operand.Outside(name), (symbol.Flags & (SymbolFlags.FunctionScopedVariable | SymbolFlags.Function | SymbolFlags.Enum | SymbolFlags.ValueModule)) != 0 && (symbol.Flags & SymbolFlags.Class) == 0));
    }

    // Phased and attributed imports may have no declaration in the compiler's
    // module graph. Keep the import binding and let the host find the module.
    private Node? HostImport(Node name)
    {
        if (name.Kind != Kind.Identifier || checker.GetSymbolAtLocationOf(name) is not { } symbol) return null;
        var binding = Declarations(symbol).FirstOrDefault(static n => n.Kind is Kind.NamespaceImport or Kind.ImportSpecifier or Kind.ImportClause);
        if (binding == null || FindAncestor(binding, static n => n.Kind == Kind.ImportDeclaration) is not { } declaration) return null;
        if (NeedsHost(declaration)) return binding;
        if (declaration.ModuleSpecifierSlot is not { } specifier || checker.ModuleResolver?.Invoke(specifier) is not { } module || !own.Contains(module))
            return null;
        return ReexportsHost(module, []) ? binding : null;
    }

    private static bool NeedsHost(Node statement) => statement.ModuleAttributesSlot != null ||
        statement.ImportClauseSlot?.OperatorKind is Kind.DeferKeyword or Kind.SourceKeyword;

    private bool ReexportsHost(SourceFile file, HashSet<SourceFile> visited)
    {
        if (!visited.Add(file) || !file.Statements().Any(static s => s.Kind == Kind.ExportDeclaration)) return false;
        foreach (var statement in file.Statements())
        {
            if (NeedsHost(statement)) return true;
            if (statement.Kind == Kind.ExportDeclaration && statement.ModuleSpecifierSlot is { } specifier &&
                checker.ModuleResolver?.Invoke(specifier) is { } from && own.Contains(from) && ReexportsHost(from, visited)) return true;
        }
        return false;
    }

    private readonly Dictionary<Node, Request> requests = [];
    private Request Ask(Module module, Node specifier)
    {
        if (requests.TryGetValue(specifier, out var prior))
        {
            if (!module.Requests.Contains(prior)) module.Requests.Add(prior);
            return prior;
        }
        var parent = specifier.Parent!;
        string? phase = parent.ImportClauseSlot?.OperatorKind switch { Kind.DeferKeyword => "defer", Kind.SourceKeyword => "source", _ => null };
        var attributes = parent.ModuleAttributesSlot?.Children.Select(a => new ImportAttribute(a.NameSlot!.Text, a.ExpressionSlot!.Text)).ToArray();
        if (module.Requests.Find(one => one.Specifier == specifier.Text && one.Phase == phase &&
            (one.Attributes ?? []).SequenceEqual(attributes ?? [])) is { } known) return known;
        var made = new Request(specifier.Text, checker.ModuleResolver?.Invoke(specifier) is { } file ? own.Contains(file) ? file.FileName : Project?.ContractModule(file)?.File : null, phase, attributes);
        module.Requests.Add(made);
        Project?.ImportSites.Add(made, At(specifier));
        return requests[specifier] = made;
    }

    // The declarations of the names that an import brings, but for those that are only types.
    private static IEnumerable<Node> Bound(Node clause) => (clause.NameSlot is null ? [] : new[] { clause }).Concat(clause.NamedBindingsSlot switch
    {
        null => [],
        { Kind: Kind.NamespaceImport } all => [all],
        var some => (some.ElementsList ?? []).Where(static one => !one.IsTypeOnly),
    });

    private bool IsUsed(Node import) => import.Symbol() is { } symbol && usedImports.Contains(symbol) && IsValue(symbol);

    // spec: CMP-SOURCE-005(8). A type-only edge erases the alias, even
    // when the class at the end of the chain also supplies a value.
    private bool IsValue(Symbol symbol) => (symbol.Flags & SymbolFlags.Value) != 0 ||
        (symbol.Flags & SymbolFlags.Alias) != 0 && checker.GetTypeOnlyAliasDeclarationEx(symbol, SymbolFlags.Value) == null &&
        (checker.GetSymbolFlags(symbol) & SymbolFlags.Value) != 0;

    // spec: CMP-HIL-013(4). An export assignment holds the value
    // of its expression, including a literal with no declaration name.
    private Variable Given(Node statement, Function start) => givens.TryGetValue(statement, out var known) ? known
        : givens[statement] = Apart(new(statement.IsExportEquals ? "exports" : "default", VariableKind.Const, T(checker.GetTypeOfExpressionAt(statement.ExpressionSlot!)), start) { IsCaptured = true });

    private void Given(Node statement)
    {
        if (FactoryExport(statement)) return;
        var (variable, value) = (Given(statement, function), Value(statement.ExpressionSlot!));
        Emit(new Op(OpKind.Declare) { Variable = variable, At = At(statement) });
        Store(variable, value, statement);
    }

    // An export of the host factory forwards the checker binding only.
    // It has no JavaScript function to capture at module initialization.
    private bool FactoryExport(Node statement) => Project?.Link != null &&
        !statement.IsExportEquals && Projects.NativeStatics.IsFactory(SymbolOf(statement.ExpressionSlot!));

    // ---- enums, namespaces and modules -------------------------------------------------------

    // An ordinary namespace is a var. A read before its first declaration sees undefined.
    private bool RuntimeNamespace(Symbol symbol) =>
        (symbol.Flags & (SymbolFlags.ValueModule | SymbolFlags.Class | SymbolFlags.Function | SymbolFlags.Enum)) == SymbolFlags.ValueModule &&
        Declarations(symbol).Any(n => n.Kind == Kind.ModuleDeclaration && (n.Flags & NodeFlags.Ambient) == 0 && own.Contains(GetSourceFileOfNode(n)!));

    // spec: TS-ENUM-005(6), CMP-HIL-013(4). A merged namespace
    // opens the enum object that aliases and imports already share.
    private bool NamespaceObject(Symbol symbol) =>
        (symbol.Flags & SymbolFlags.Enum) != 0 || RuntimeNamespace(symbol);

    private Space? SpaceOf(Symbol symbol)
    {
        if (Project?.Definition(symbol) is Operand.Whole whole) return whole.Space;
        if (spaces.TryGetValue(symbol, out var known)) return known;
        if (!IsOwn(symbol) || IsPromised(symbol) || (symbol.Flags & (SymbolFlags.Enum | SymbolFlags.ValueModule)) == 0) return null;
        var declared = Declarations(symbol).First(node => own.Contains(GetSourceFileOfNode(node)!));
        var file = GetSourceFileOfNode(declared)!;
        var isModule = declared is SourceFile;
        var made = spaces[symbol] = isModule ? modules[file].Space : new(Unique(symbol.Name), (symbol.Flags & SymbolFlags.Enum) != 0 ? SpaceKind.Enum : SpaceKind.Namespace, file.FileName);
        if (made.Kind == SpaceKind.Namespace)
            foreach (var part in Declarations(symbol).Where(static node => node.Kind == Kind.ModuleDeclaration))
                Inside(part, made.Exports, modules[file]);
        return made;
    }

    // `namespace A.B { }` gives B, and what stands in the block gives itself where it says so.
    private void Inside(Node declaration, List<Export> exports, Module module)
    {
        if (declaration.BodySlot is { Kind: Kind.ModuleDeclaration } inner) Give(exports, module, inner.NameSlot!.Text, inner.Symbol());
        else
            foreach (var statement in declaration.BodySlot?.Statements() ?? [])
                Declares(statement, exports, module);
    }

    // ---- what functions and classes are called -----------------------------------------------

    // The text that `f.name` gives, by the rules of the standard: the name it is declared with, or that of the variable or
    // the member it is first put in. Null where only the key says it, which is worked out when the program runs.
    private string? CalledBy(Node node)
    {
        if (node.Kind == Kind.Constructor) return node.Parent is { } @class ? CalledBy(@class) : "";
        if (node.NameSlot is { } name)
            return KnownName(name) switch
            {
                null => null,
                ['[', .. var symbol, ']'] => Accessor(node) + "[" + symbol + "]",
                var known => Accessor(node) + known,
            };
        if (HasSyntacticModifier(node, ModifierFlags.Default)) return "default";
        var outer = node;
        while (outer.Parent is { Kind: Kind.ParenthesizedExpression } around) outer = around;
        return outer.Parent switch
        {
            { Kind: Kind.VariableDeclaration or Kind.Parameter or Kind.BindingElement, NameSlot: { Kind: Kind.Identifier } held } parent when parent.InitializerSlot == outer => held.Text,
            { Kind: Kind.PropertyAssignment or Kind.PropertyDeclaration, NameSlot: { } held } parent when parent.InitializerSlot == outer => KnownName(held),
            { Kind: Kind.ShorthandPropertyAssignment, NameSlot: { } held } parent when parent.ObjectAssignmentInitializerSlot == outer => held.Text,
            { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken or Kind.QuestionQuestionEqualsToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken, LeftSlot: { Kind: Kind.Identifier } held } parent when parent.RightSlot == outer => held.Text,
            { Kind: Kind.ExportAssignment, IsExportEquals: false } => "default",
            _ => "",
        };

        // A type is what TypeScript says of a key, and the name is what the key turns out to be.
        string? KnownName(Node name) => name.Kind == Kind.ComputedPropertyName && SkipParentheses(name.ExpressionSlot!) is not { Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral } && MemberName(name) is not ['[', ..] ? null : MemberName(name);

        static string Accessor(Node node) => node.Kind == Kind.GetAccessor ? "get " : node.Kind == Kind.SetAccessor ? "set " : "";
    }

    // Which files of JavaScript are a SyntaxError.
    internal void Refuse(Program program, IEnumerable<SourceFile> given)
    {
        foreach (var file in given.Where(file => file.Format != JavaScriptFormat.Unsaid && modules.ContainsKey(file)))
        {
            var module = modules[file];
            var said = module.Errors.Select(static error => (error.Code, error.At.Start, error.Message, false)).Concat(file.Sloppy.Select(static one => (one.ExternalCode, one.Span.Start, one.Message, true)));
            module.Refusal = file.Refused is { } unread ? new(unread.ExternalCode, unread.Message, At(file, unread.Span.Start))
                : EarlyErrors.Of(file, said, node => Start(node, file), IsStrict, specifier => checker.ModuleResolver?.Invoke(specifier), script) is var (position, message) ? new(null, message, At(file, position)) : null;
        }
        foreach (var file in given.Where(file => file.Format == JavaScriptFormat.Module && modules.ContainsKey(file)))
            foreach (var statement in file.Statements())
                if (statement.ModuleAttributesSlot is { } attributes)
                {
                    HashSet<string> names = [];
                    foreach (var attribute in attributes.Children)
                    {
                        var key = attribute.NameSlot!;
                        if (!names.Add(key.Text)) modules[file].Refusal ??= new(null, "Duplicate import attribute", At(key));
                        if (key.Text == "type" && attribute.ExpressionSlot!.Text is "json" or "bytes" or "text" &&
                            Wanted(statement).Any(one => one.Text != "default"))
                            modules[file].Refusal ??= new(null, "A data module gives only default", At(statement));
                    }
                }
        // A name that a module asks for has to be there, and to be one: what two others give by `export *` is none.
        foreach (var file in given.Where(file => file.Format == JavaScriptFormat.Module && modules.TryGetValue(file, out var module) && module.Refusal is null))
            foreach (var statement in file.Statements().Where(static statement => statement.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration))
                if (statement.ImportClauseSlot?.OperatorKind != Kind.SourceKeyword && statement.ModuleSpecifierSlot is { } specifier && statement.ModuleAttributesSlot == null && checker.ModuleResolver?.Invoke(specifier) is { Format: JavaScriptFormat.Module } from && own.Contains(from) &&
                    Wanted(statement).FirstOrDefault(name => Meant(from.FileName, name.Text, []) is null) is { Node: { } at } missing)
                {
                    modules[file].Refusal ??= new(null, $"'{missing.Text}' is not given by {specifier.Text}", At(at));
                    break;
                }

        static IEnumerable<(Node Node, string Text)> Wanted(Node statement) => statement.Kind == Kind.ExportDeclaration
            ? (statement.ExportClauseSlot?.ElementsList ?? []).Select(static one => (one, (one.PropertyNameSlot ?? one.NameSlot!).Text))
            : (statement.ImportClauseSlot?.NameSlot is { } whole ? new[] { (whole, "default") } : []).Concat((statement.ImportClauseSlot?.NamedBindingsSlot?.ElementsList ?? []).Select(static one => (one, (one.PropertyNameSlot ?? one.NameSlot!).Text)));

        (string File, string Name)? Meant(string file, string name, HashSet<(string, string)> seen)
        {
            if (!seen.Add((file, name)) || modules.Values.FirstOrDefault(module => module.File == file) is not { } module) return null;
            if (module.Exports.Find(one => one.Name == name) is { } direct)
                return direct.From is { Phase: "source" } source ? (source.Specifier, "source") :
                    direct.From is not { File: { } from } ? (file, name) : direct.Of == "*" || !IsModule(from) ? (from, direct.Of!) : Meant(from, direct.Of!, seen);
            if (name == "default") return null;
            var found = module.Exports.Where(static one => one.Name == "*").Select(star => star.From?.File is { } via ? IsModule(via) ? Meant(via, name, [.. seen]) : (via, name) : ((string, string)?)(file, name)).OfType<(string, string)>().Distinct().ToList();
            return found.Count == 1 ? found[0] : null;
        }

        bool IsModule(string file) => modules.Keys.First(one => one.FileName == file).Format == JavaScriptFormat.Module;
    }

    // A module and a class are strict, and so is what says "use strict", with all that is in it.
    private bool IsStrict(Node node)
    {
        if (script?.Strict == true) return true;
        Node? below = null;
        for (var at = node; at is not null; below = at, at = at.Parent)
            if (IsClassLike(at) && below?.Kind != Kind.Decorator || at is SourceFile file && (file.Format == JavaScriptFormat.Unsaid ? IsExternalModule(file) || options.GetStrictOptionValue(options.AlwaysStrict) : file.Format == JavaScriptFormat.Module) || Says(at is SourceFile whole ? whole.Statements() : at.BodySlot is { Kind: Kind.Block } body && IsFunctionLikeDeclaration(at) ? body.Statements() : [])) return true;
        return false;

        static bool Says(IReadOnlyList<Node> statements) => statements.TakeWhile(static one => one is { Kind: Kind.ExpressionStatement, ExpressionSlot.Kind: Kind.StringLiteral }).Any(static one => one.ExpressionSlot is { Text: "use strict" } literal && literal.End - Start(literal, GetSourceFileOfNode(literal)!) == 12);
    }

    // ---- JSX ---------------------------------------------------------------------------------

    // What makes an element of the file, as the settings say it or a comment at its top.
    private Jsx MadeOfJsx(Node node)
    {
        var file = GetSourceFileOfNode(node)!;
        var module = modules[file];
        if (module.Jsx is { } known) return known;
        var said = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in Checker.JsxPragmas(file.SourceText)) said[name] = value;
        var from = said.GetValueOrDefault("jsximportsource") ?? options.JsxImportSource;
        var runtime = said.GetValueOrDefault("jsxruntime");
        if (runtime != "classic" && (runtime == "automatic" || !string.IsNullOrEmpty(from) || options.Jsx is "react-jsx" or "react-jsxdev"))
        {
            var isDev = options.Jsx == "react-jsxdev";
            var source = (string.IsNullOrEmpty(from) ? "react" : from) + (isDev ? "/jsx-dev-runtime" : "/jsx-runtime");
            if (!module.Requests.Exists(one => one.Specifier == source)) module.Requests.Insert(0, new(source, null));
            return module.Jsx = new(source, isDev ? "jsxDEV" : "jsx", "Fragment");
        }
        var owner = options.ReactNamespace ?? "React";
        return module.Jsx = new(null, said.GetValueOrDefault("jsx") ?? options.JsxFactory ?? owner + ".createElement", said.GetValueOrDefault("jsxfrag") ?? options.JsxFragmentFactory ?? owner + ".Fragment");
    }

    // What `React.createElement` or `h` is at an element, and what it is read from.
    private (Operand Value, Operand? Owner) Maker(string path, Node element)
    {
        var parts = path.Split('.');
        var name = new Node(Kind.Identifier, -1, -1) { Text = parts[0], Parent = element };
        var place = At(element);
        var symbol = Added(name, element);
        Operand value = symbol is not null && ValueOf(symbol) is { } known ? known is Operand.Named { Variable: var variable } ? ValueOf(variable, element) : known
            : Emit(new Op(OpKind.Global) { Name = symbol is not null && !IsLibrary(symbol) && PackageOf(symbol, name) is { } package ? $"{package}#{symbol.Name}" : ImportedFrom(name) is { } from ? $"{from}#{parts[0]}" : parts[0], IsOpen = symbol is null, Detail = Op.Added, At = place }, new("any", Kinds.Any));
        Operand? owner = null;
        foreach (var member in parts.Skip(1))
            value = Emit(new Op(OpKind.Read) { Operands = [owner = value], Name = member, IsOpen = true, Detail = Op.Added, At = place }, new("any", Kinds.Any));
        return (value, owner);
    }
}
