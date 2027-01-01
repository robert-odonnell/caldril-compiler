using System.Collections.Immutable;
using System.Globalization;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend;

public enum TypeScriptSymbolKind
{
    Unknown,
    Variable,
    Parameter,
    Function,
    Class,
    Interface,
    Property,
    Method,
    Accessor,
    Constructor,
    TypeParameter,
    TypeAlias,
    Enum,
    EnumMember,
    Namespace,
    Alias,
}

// Key equality spans snapshots. Symbol equality within a snapshot is also
// reference equality. A declaration key identifies one part of a merged symbol.
public sealed record TypeScriptSymbolKey(string Path, string QualifiedName, TypeScriptSymbolKind Kind, string Disambiguator);

// Name ranges are half-open UTF-16 offsets after removing an initial BOM.
// Each SourceId is the one-based position of its path in SourcePaths.
public sealed record TypeScriptSymbol(string Name, TypeScriptSymbolKind Kind, string QualifiedName, bool IsExported,
    TypeScriptSymbolKey Key, ImmutableArray<TypeScriptSymbolKey> DeclarationKeys,
    ImmutableArray<SourceSpan> Declarations, ImmutableArray<SourceSpan> References);

public sealed partial class TypeScriptAnalysis
{
    // Project sources' names are read within their own budgets (SourceBudgets). nameStarts[i]
    // is the index in namesInSourceOrder of source i's first name.
    private ImmutableArray<TypeScriptSymbol> ReadSymbols(ImmutableArray<SourceFile> sources, int projectCount,
        SourceBudgets? budgets, out int projectNames)
    {
        projectNames = 0;
        var occurrences = new Dictionary<Symbol, List<Node>>();
        var firstSeen = new List<Symbol>();
        var exports = new HashSet<Symbol>();
        // The names in source order, each beside the symbols it stands for.
        var found = new List<(Node Node, Symbol Symbol, bool First)>();
        var named = new List<(Node Node, Symbol Symbol, bool First)>();
        for (var i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            nameStarts[i] = named.Count;
            if (budgets is null || i >= projectCount)
                Read();
            else if (!budgets.Charge(i, Read) || checker.TypeLimitReached && budgets.RefuseAtTypeLimit(i, checker))
                throw new AnalysisRestartException();
            if (i + 1 == projectCount)
                projectNames = named.Count;

            void Read()
            {
                if (checker.GetSymbolOfDeclaration(source) is { } module)
                    foreach (var (_, exported) in checker.GetExportsOfModuleOf(module).All())
                        exports.UnionWith(Targets(exported));
                Visit(source);
                named.AddRange(found.OrderBy(static name => name.Node.Pos));
                found.Clear();
            }
        }
        nameStarts[sources.Length] = named.Count;

        // Give same-named symbols their ordinals in declaration order. A use
        // before a declaration or a newly added import cannot change that order.
        // A symbol the checker made, which no name declares, comes after all of them.
        var ordinals = new Dictionary<(string Path, string Name, TypeScriptSymbolKind Kind), int>();
        var symbols = ImmutableArray.CreateBuilder<TypeScriptSymbol>(occurrences.Count);
        foreach (var (symbol, names, anchor) in firstSeen
            .Select(s => (s, Names: occurrences[s], Anchor: Anchor(s)))
            .OrderBy(item => item.Names.Any(name => Declaration(item.s, name) is not null) ? 0 : 1)
            .ThenBy(item => item.Anchor?.Pos))
        {
            CompilationBudget.Checkpoint();
            var path = anchor is null ? "" : GetSourceFileOfNode(anchor).FileName;
            var name = Spelling(symbol, anchor);
            var qualified = QualifiedName(anchor, name);
            var kind = KindOf(symbol, anchor);
            var group = (path, qualified, kind);
            var ordinal = ordinals[group] = ordinals.GetValueOrDefault(group) + 1;
            var key = new TypeScriptSymbolKey(path, qualified, kind, ordinal.ToString(CultureInfo.InvariantCulture));

            var declarations = ImmutableArray.CreateBuilder<SourceSpan>();
            var keys = ImmutableArray.CreateBuilder<TypeScriptSymbolKey>();
            var references = ImmutableArray.CreateBuilder<SourceSpan>();
            var partNumbers = new Dictionary<(string Path, Kind Kind), int>();
            foreach (var occurrence in names)
            {
                CompilationBudget.Checkpoint();
                var span = spans.Of(occurrence);
                // A renamed import is a use of its target. An unresolved alias
                // instead keeps its own local binding.
                if (Declaration(symbol, occurrence) is not { } declaration)
                {
                    references.Add(span);
                    continue;
                }
                declarations.Add(span);
                var part = (Path: SourcePaths[span.Source.Value - 1], declaration.Kind);
                var index = partNumbers[part] = partNumbers.GetValueOrDefault(part) + 1;
                keys.Add(key with
                {
                    Path = part.Path,
                    Disambiguator = string.Create(CultureInfo.InvariantCulture, $"{ordinal}/{part.Kind}/{index}"),
                });
            }
            var entry = new TypeScriptSymbol(name, kind, qualified, exports.Contains(symbol),
                key, keys.ToImmutable(), declarations.ToImmutable(), references.ToImmutable());
            symbols.Add(entry);
            bySymbol.Add(symbol, entry);
        }
        foreach (var (node, symbol, first) in named)
        {
            CompilationBudget.Checkpoint();
            var name = new NamedSymbol(node, bySymbol[symbol], Declaration(symbol, node),
                (symbol.Flags & SymbolFlags.Value) != 0, first);
            namesInSourceOrder.Add(name);
            if (first)
                byName.Add(node, name);
        }
        return symbols.MoveToImmutable();

        void Visit(Node node)
        {
            CompilationBudget.Checkpoint();
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind is Kind.Identifier or Kind.PrivateIdentifier or Kind.StringLiteral or Kind.NumericLiteral or Kind.NoSubstitutionTemplateLiteral)
            {
                // The public index tracks named values and types. Module paths and
                // meta-property syntax are navigation targets only in the checker.
                if (Checker.IsModuleSpecifierLiteral(node) || node.Parent?.Kind == Kind.MetaProperty)
                    return;
                checker.BeginNavigation(node);
                var first = true;
                var symbol = node.Parent?.Kind == Kind.ShorthandPropertyAssignment && node.Parent.Name() == node
                    ? checker.GetResolvedSymbol(node)
                    : checker.NavigationSymbol(node);
                if (symbol is not null && !checker.IsUnknownSymbol(symbol) && (checker.GetCheckFlags(symbol) & (CheckFlags.Unresolved | CheckFlags.IndexSymbol)) == 0)
                {
                    foreach (var target in Targets(symbol, node))
                    {
                        Add(node, target, first);
                        first = false;
                    }
                }
                if (SecondSymbol(node) is { } second)
                    Add(node, second, first);
            }
            else if (IsComputedMemberName(node))
            {
                // The brackets name the member. The names inside them are uses.
                checker.BeginNavigation(node);
                if (checker.GetSymbolOfDeclaration(node.Parent!) is { } member)
                    Add(node, member, first: true);
            }
            foreach (var child in node.Children)
                Visit(child);
        }

        void Add(Node node, Symbol symbol, bool first)
        {
            CompilationBudget.Checkpoint();
            if (!occurrences.TryGetValue(symbol, out var names))
            {
                firstSeen.Add(symbol);
                occurrences.Add(symbol, names = []);
            }
            names.Add(node);
            found.Add((node, symbol, first));
        }
    }

    // The brackets of a member such as [key]() { }. A literal key is itself the member's name,
    // and a key in a destructuring assignment names a member declared elsewhere.
    private static bool IsComputedMemberName(Node node) =>
        node is { Kind: Kind.ComputedPropertyName, Parent: { } member } && IsDeclarationName(node) &&
        !IsStringOrNumericLiteralLike(node.Expression()!) &&
        !(member.Parent is { Kind: Kind.ObjectLiteralExpression } literal && IsAssignmentTarget(literal));

    // The checker encodes a class id in private symbols. Named default exports likewise have
    // a different public and declared spelling. A computed member has the name its key's type
    // gives it, or its key as written where that is a symbol or not known.
    private static string Spelling(Symbol symbol, Node? declaration) => declaration?.Name() switch
    {
        { Text.Length: > 0 } name => name.Text,
        { Kind: Kind.ComputedPropertyName } computed when
            symbol.Name == InternalSymbolName.Computed || Checker.IsLateBoundName(symbol.Name) =>
            $"[{GetSourceFileOfNode(computed)!.SourceText[computed.Expression()!.Pos..computed.Expression()!.End].Trim()}]",
        _ => symbol.Name,
    };

    // The other symbol of a name with two: `{ name }` uses a variable and declares a property,
    // and a parameter property declares a property and the parameter its constructor reads.
    private Symbol? SecondSymbol(Node name) => name.Parent switch
    {
        { Kind: Kind.ShorthandPropertyAssignment } property when property.Name() == name &&
            !IsAssignmentTarget(property.Parent!) => checker.GetSymbolOfDeclaration(property),
        { Kind: Kind.Parameter, Parent: { } constructor } parameter when parameter.Name() == name &&
            IsParameterPropertyDeclaration(parameter, constructor) => constructor.LocalsSlot?.Get(name.Text),
        _ => null,
    };

    private static Node? Declaration(Symbol symbol, Node name)
    {
        if ((symbol.Flags & SymbolFlags.Assignment) != 0 &&
            WalkUpParenthesizedExpressions(name.Parent)?.Parent is { Kind: Kind.BinaryExpression } assignment &&
            symbol.Declarations?.Contains(assignment) == true && GetNameOfDeclaration(assignment) == name)
            return assignment;
        var site = name.Parent?.Kind == Kind.ComputedPropertyName && IsStringOrNumericLiteralLike(name) ? name.Parent : name;
        return IsDeclarationName(site) && symbol.Declarations?.Contains(site.Parent!) == true ? site.Parent : null;
    }

    // The symbols a name's symbol stands for. The checker makes a symbol for a property of a
    // union, an intersection, a mapped, spread or instantiated type: a use of it is a use of
    // each property declared for it. One that stands for no declaration is its own target.
    // A re-export beside a local declaration of the same name is one symbol with two meanings:
    // its import and export specifiers use both, and any other name uses one of them.
    private Symbol[] Targets(Symbol symbol, Node? site = null)
    {
        if ((symbol.Flags & SymbolFlags.Alias) != 0)
        {
            var isType = site is not null && Checker.MeaningAt(site) != SymbolFlags.Value;
            var target = checker.ResolveAliasOf(symbol, isType ? Checker.MeaningAt(site!) : SymbolFlags.Value) ?? symbol;
            if (!isType && (site is null || site.Parent?.Kind is Kind.ImportSpecifier or Kind.ExportSpecifier) &&
                checker.ResolveAliasOf(symbol, SymbolFlags.Type) is { } type && type != target)
                return [.. Declared(target, site).Concat(Declared(type, site)).Distinct()];
            symbol = target;
        }
        return Declared(symbol, site);
    }

    private Symbol[] Declared(Symbol symbol, Node? site)
    {
        symbol = checker.GetExportSymbolOfSymbol(checker.GetModuleMemberSource(symbol, site));
        if ((symbol.Flags & SymbolFlags.Transient) == 0)
            return [symbol];
        var roots = checker.GetRootSymbols(symbol);
        if (roots is [var root])
            return [root];
        Symbol[] declared = [.. roots.Where(static candidate => candidate.Declarations is { Count: > 0 }).Distinct()];
        return declared.Length != 0 ? declared : [symbol];
    }

    // Merging script declarations from different files must be independent of
    // their order on the command line. The declaration ranges retain input order.
    private static Node? Anchor(Symbol symbol) =>
        symbol.Declarations?.MinBy(static node => GetSourceFileOfNode(node).FileName, StringComparer.Ordinal)
            ?? symbol.ValueDeclaration;

    private static string QualifiedName(Node? declaration, string name)
    {
        var names = new Stack<string>();
        names.Push(name);
        // Property assignment declarations are siblings of their owning
        // function. Include the receiver in the key just like a class name.
        if (declaration is { Kind: Kind.BinaryExpression, LeftSlot.ExpressionSlot: { } receiver })
        {
            while (IsPropertyAccessExpression(receiver))
            {
                names.Push(receiver.Name()!.Text);
                receiver = receiver.Expression()!;
            }
            if (IsIdentifier(receiver))
                names.Push(receiver.Text);
        }
        for (var parent = declaration?.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.Kind == Kind.Constructor)
                names.Push("constructor");
            else if (parent.IsDeclarationNode() && parent.Name() is { Text.Length: > 0 } owner)
                names.Push(owner.Text);
        }
        return string.Join('.', names);
    }

    private static TypeScriptSymbolKind KindOf(Symbol symbol, Node? declaration)
    {
        // A class, function or enum can also supply the exports of a namespace.
        // Classify the merged symbol independently of which part came first.
        var flags = symbol.Flags;
        if ((flags & SymbolFlags.Class) != 0) return TypeScriptSymbolKind.Class;
        if ((flags & SymbolFlags.Function) != 0) return TypeScriptSymbolKind.Function;
        if ((flags & SymbolFlags.Enum) != 0) return TypeScriptSymbolKind.Enum;
        if ((flags & SymbolFlags.Interface) != 0) return TypeScriptSymbolKind.Interface;
        if ((flags & SymbolFlags.TypeAlias) != 0) return TypeScriptSymbolKind.TypeAlias;
        if ((flags & SymbolFlags.TypeParameter) != 0) return TypeScriptSymbolKind.TypeParameter;
        if ((flags & SymbolFlags.Module) != 0) return TypeScriptSymbolKind.Namespace;
        if ((flags & SymbolFlags.EnumMember) != 0) return TypeScriptSymbolKind.EnumMember;
        if ((flags & SymbolFlags.Constructor) != 0) return TypeScriptSymbolKind.Constructor;
        if ((flags & SymbolFlags.Method) != 0) return TypeScriptSymbolKind.Method;
        if ((flags & SymbolFlags.Accessor) != 0) return TypeScriptSymbolKind.Accessor;
        if ((flags & SymbolFlags.Property) != 0) return TypeScriptSymbolKind.Property;
        if ((flags & SymbolFlags.Alias) != 0) return TypeScriptSymbolKind.Alias;
        if (declaration is not null && IsPartOfParameterDeclaration(declaration)) return TypeScriptSymbolKind.Parameter;
        if ((flags & SymbolFlags.Variable) != 0) return TypeScriptSymbolKind.Variable;
        return TypeScriptSymbolKind.Unknown;
    }
}
