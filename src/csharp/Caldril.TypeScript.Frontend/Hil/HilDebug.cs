using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal Dictionary<Variable, Func<string?>> DebugTypes { get; } = [];
    internal Func<Caldril.Shapes.View, string, string?>? DebugMemberType { get; set; }
    internal HashSet<Variable> HiddenModuleBindings { get; } = [];
    internal Dictionary<(Class, string, bool Static), Func<string?>> FieldTypes { get; } = [];
    internal bool IsEntry(string file) => file == project.MainFile;
    internal bool Debug => project.Debug;
    internal bool NamesFunctions => project.Debug || project.ReleaseNames;
    // spec: CMP-HIL-026(2). Equal operands can denote different reads.
    internal Dictionary<Operand.Named, IrSpan> Reads { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<Function, string?> Names { get; } = [];
    internal Dictionary<Variable, IrSpan?> Scopes { get; } = [];
    internal Dictionary<Variable, IrSpan?> Declarations { get; } = [];
    private readonly Dictionary<string, int> sources = project.Files.Select((file, i) => (Path: project.Link != null && project.MainFile == null ? project.ModuleName + "/" + file.Path : file.Path, i))
        .ToDictionary(pair => pair.Path, pair => pair.i, StringComparer.Ordinal);

    internal Dictionary<Place, IrSpan>? ObjectSpans { get; init; }
    internal Dictionary<IrSpan, (uint Line, uint Column)> ObjectPositions { get; } = [];

    internal int Source(string file) => sources[file];

    // spec: RMOD-SECTIONS-012(2)
    internal (uint Line, uint Column) CheckPosition(IrSpan span)
    {
        if (ObjectSpans != null) return ObjectPositions[span];
        if (span.Source >= layout.Files.Length)
        {
            var (owner, offset) = origins[span.Source];
            return owner.CheckPosition(span with { Source = span.Source - offset });
        }
        var file = layout.Files[span.Source].File;
        var (line, column) = Checking.ErrorRanges.GetLineAndCharacterOfPosition(file, spans.Position(file, span.Start));
        return ((uint)line + 1, (uint)column + 1);
    }

    internal IrSpan? Span(Place place) => ObjectSpans != null
        ? ObjectSpans.TryGetValue(place, out var saved) ? saved : null
        : place.File != null && place.End > place.Start && sources.TryGetValue(place.File, out var i)
        ? i < layout.Files.Length ? spans.DebugSpan(layout.Files[i].File, place.Start, place.End)
            : origins[i].Owner.Span(place) is { } other ? other with { Source = i } : null : null;
}

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-026(1)
    internal void DebugNames()
    {
        if (Project?.NamesFunctions != true) return;
        foreach (var (node, code) in functions)
            Project.Names[code] = SourceNameOf(node);
        if (!Project.Debug) return;
        Project.DebugMemberType = WrittenMemberType;
        // spec: CMP-DRIVER-005(11,12). A constructor parameter can
        // declare an instance field. Static fields have a separate namespace.
        foreach (var (node, type) in classes)
            foreach (var member in node.Members().Concat(ParameterFields(node)))
            {
                if (member.Kind is not (Kind.PropertyDeclaration or Kind.Parameter) ||
                    member.Symbol() is not { } field || member.NameSlot is not { } key || MemberName(key) is not { } name)
                    continue;
                var isStatic = HasSyntacticModifier(member, ModifierFlags.Static);
                if (isStatic && node is not { Parent: SourceFile, Kind: Kind.ClassDeclaration }) continue;
                Project.FieldTypes[(type, name, isStatic)] = () => WrittenTypeOf(checker, field);
            }
        foreach (var (symbol, variable) in variables)
        {
            if (variable.Owner.Kind == FunctionKind.Module && symbol.ValueDeclaration is { } site &&
                FindAncestor(site, static n => n.Kind == Kind.ModuleBlock) != null)
                Project.HiddenModuleBindings.Add(variable);
            // spec: CMP-DRIVER-005(11). A call-only const arrow is named by its function.
            if (variable is { Owner.Kind: FunctionKind.Module, Kind: VariableKind.Const } &&
                symbol.ValueDeclaration is { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial,
                    NameSlot: { Kind: Kind.Identifier } name } arrow && SkipParentheses(initial).Kind == Kind.ArrowFunction &&
                UsesOf(symbol, arrow, name.Text) is { Count: > 0 } uses &&
                uses.All(static use => SkipOuterParentheses(use) is var outer &&
                    outer.Parent is { Kind: Kind.CallExpression } call && call.ExpressionSlot == outer))
                Project.HiddenModuleBindings.Add(variable);
            Project.DebugTypes[variable] = () => WrittenTypeOf(checker, symbol);
            if (variable.Kind is VariableKind.Const or VariableKind.Let or VariableKind.Catch &&
                symbol.ValueDeclaration is { } declaration &&
                FindAncestor(declaration, static n => n.Kind is Kind.Block or Kind.SourceFile or Kind.ForStatement or
                    Kind.ForInStatement or Kind.ForOfStatement or Kind.CatchClause) is { } scope)
            {
                Project.Scopes[variable] = Project.Span(At(scope));
                if (variable.Owner.IsGenerator) Project.Declarations[variable] = Project.Span(At(declaration));
            }
        }
    }

    // spec: CMP-DRIVER-005(12). A literal may initialize only one arm of
    // its declared member's type. Preserve the contextual type when available.
    private string? WrittenMemberType(Caldril.Shapes.View view, string name)
    {
        if (storage.Origin(view) is not { } type) return null;
        if (type.Symbol?.Declarations is [{ Kind: Kind.ObjectLiteralExpression } literal] &&
            (storage.ArgumentPlaces.GetValueOrDefault(literal) ?? checker.GetContextualTypeOf(literal)) is { } context &&
            checker.GetTypeOfPropertyOfType(checker.GetNonNullableType(context), name) is { } member)
            return checker.TypeToString(member);
        return checker.GetPropertyOfType(type, name) is { } field ? WrittenTypeOf(checker, field) : null;
    }

    private static string? SourceNameOf(Node node)
    {
        if (node.Kind is Kind.SourceFile)
            return null;
        if (node.Kind is Kind.ClassDeclaration or Kind.ClassExpression)
            return $"new {node.Name()?.Text ?? "(anonymous)"}";
        var owner = node.Parent is { Kind: Kind.ClassDeclaration or Kind.ClassExpression } @class ? @class.Name()?.Text ?? "(anonymous)" : null;
        if (node.Kind == Kind.Constructor)
            return $"new {owner}";
        var name = node.Name() ?? (node.Kind is Kind.ArrowFunction or Kind.FunctionExpression ? AssignedName(node) : null);
        if (name is null)
            return node.Kind is Kind.ArrowFunction or Kind.FunctionExpression or Kind.FunctionDeclaration ? "(anonymous)" : null;
        if (name.Text is not { Length: > 0 } text)
            return null;
        var accessor = node.Kind == Kind.GetAccessor ? "get " : node.Kind == Kind.SetAccessor ? "set " : "";
        return owner is null ? accessor + text : $"{accessor}{owner}.{text}";

        static Node? AssignedName(Node function)
        {
            var parent = function.Parent;
            while (parent is { Kind: Kind.ParenthesizedExpression })
                parent = parent.Parent;
            if (parent is { Kind: Kind.VariableDeclaration or Kind.PropertyAssignment or Kind.PropertyDeclaration })
                return parent.Name();
            return parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken, LeftSlot: { Kind: Kind.Identifier } left } ? left : null;
        }
    }

    private static string? WrittenTypeOf(Checker checker, Symbol symbol)
    {
        var type = checker.GetTypeOfSymbol(symbol);
        // `const n = 5` is a number: its value says the rest.
        if ((type.Flags & TypeFlags.EnumLiteral) == 0)
        {
            if ((type.Flags & TypeFlags.NumberLiteral) != 0)
                return "number";
            if ((type.Flags & TypeFlags.StringLiteral) != 0)
                return "string";
            if ((type.Flags & TypeFlags.BigIntLiteral) != 0)
                return "bigint";
            if ((type.Flags & TypeFlags.BooleanLiteral) != 0)
                return "boolean";
        }
        var isGeneric = false;
        for (var at = symbol.ValueDeclaration; at is not null && !isGeneric; at = at.Parent)
            isGeneric = at.TypeParameters().Count != 0;
        return isGeneric && checker.CouldContainTypeVariables(type) ? null : checker.TypeToString(type);
    }
}
