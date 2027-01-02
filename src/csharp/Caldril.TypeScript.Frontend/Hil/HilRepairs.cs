using System.Collections.Immutable;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // spec: CMP-SOURCE-009(1), CMP-HIL-007(2). Keep the checker's
    // diagnostic at the assignment and point to each failing JSON field.
    internal ImmutableArray<DiagnosticNote> JsonStoreNotes(Checker checker, Node site)
    {
        var root = site switch
        {
            { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } => initial,
            { Parent: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } binding } when binding.NameSlot == site => initial,
            _ => site,
        };
        if (!IsExpressionNode(root) || checker.GetContextualTypeOf(root) is not { } context) return [];
        // A union with other accepted arguments flattens JsonValue. Its
        // recursive array arm still names the original library alias.
        var json = JsonType(checker, context);
        if (json == null || checker.IsTypeAssignableTo(checker.GetTypeAtLocation(root), context)) return [];

        var notes = ImmutableArray.CreateBuilder<DiagnosticNote>();
        Visit(root, "");
        return notes.ToImmutable();

        void Visit(Node expression, string path)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            var value = SkipParentheses(expression);
            if (value.Kind == Kind.ObjectLiteralExpression)
            {
                foreach (var property in value.PropertiesList ?? [])
                    if (property.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment &&
                        property.NameSlot is { Kind: Kind.Identifier or Kind.StringLiteral } name)
                        Visit(property.InitializerSlot ?? name, name.Kind == Kind.StringLiteral
                            ? path + "[" + spans.Text(name) + "]" : path.Length == 0 ? name.Text : path + "." + name.Text);
                return;
            }
            if (value.Kind == Kind.ArrayLiteralExpression)
            {
                foreach (var item in value.ElementsList ?? [])
                    if (item.Kind is not (Kind.SpreadElement or Kind.OmittedExpression)) Visit(item, path + "[]");
                return;
            }
            var type = checker.GetTypeAtLocation(value);
            if (checker.IsTypeAssignableTo(type, json)) return;
            var where = path.Length == 0 ? "" : $" at '{path}'";
            var advice = $"A value of type '{checker.TypeToString(type)}' cannot be stored as 'JsonValue'{where}. ";
            advice += type.Symbol is { } symbol && (symbol.Flags & SymbolFlags.Class) != 0
                ? ClassAdvice(value, type, symbol.Name)
                : "Convert it to JSON data before storing it.";
            notes.Add(new(spans.Of(value), advice));
        }

        IEnumerable<Symbol> Fields(Type type) => checker.GetPropertiesOf(type).Where(field =>
            field.ValueDeclaration is { Kind: Kind.PropertyDeclaration or Kind.Parameter, NameSlot.Kind: Kind.Identifier } declaration &&
            (declaration.ModifierFlags() & (ModifierFlags.Private | ModifierFlags.Protected | ModifierFlags.Static)) == 0 &&
            field.Name != "__proto__");

        string ClassAdvice(Node value, Type type, string name)
        {
            const string explain = "A class instance is not JSON data. Build an object from its fields.";
            var bind = value.Kind is not (Kind.Identifier or Kind.ThisKeyword);
            if (bind && (value.Kind != Kind.NewExpression || name.Length == 0)) return explain;
            var receiver = bind ? char.ToLowerInvariant(name[0]) + name[1..] : spans.Text(value);
            List<string> members = [];
            List<string> nested = [];
            foreach (var field in Fields(type))
            {
                var slot = checker.GetTypeOfSymbol(field);
                var read = receiver + "." + field.Name;
                if (checker.IsTypeAssignableTo(slot, json)) members.Add($"{field.Name}: {read}");
                else if (checker.GetNonNullableType(slot) is { Symbol: { } child } present &&
                    (child.Flags & SymbolFlags.Class) != 0)
                {
                    // Give one bounded example. Do not follow recursive graphs.
                    if (Fields(present).Take(2).ToArray() is [var key] && checker.IsTypeAssignableTo(checker.GetTypeOfSymbol(key), json))
                        members.Add($"{field.Name}: {read}" + (present == slot ? "." + key.Name : "?." + key.Name + " ?? null"));
                    else nested.Add(field.Name);
                }
            }
            if (members.Count == 0) return explain;
            var example = $" For example, write '{{ {string.Join(", ", members)} }}'";
            example += bind ? $", with the instance bound to '{receiver}'." : ".";
            foreach (var field in nested)
                example += $" '{field}' holds a class instance too. Build it from its fields the same way.";
            return explain + example;
        }
    }

    private Type? JsonType(Checker checker, Type target)
    {
        if (target.Alias?.Symbol is { Name: "JsonValue" } alias && Builtin(alias)) return target;
        if ((target.Flags & TypeFlags.Union) != 0)
            foreach (var arm in target.Types())
                if (checker.IsArrayType(arm) && checker.GetTypeArguments(arm) is [var item] &&
                    item.Alias?.Symbol is { Name: "JsonValue" } symbol && Builtin(symbol) &&
                    checker.IsTypeAssignableTo(item, target)) return item;
        return null;
    }

    // A profile error retains its level and reason. The note identifies the
    // JSON field, which may be inside an inferred map result.
    internal Caldril.Diagnostics.Diagnostic JsonPlacement(Op op, Checker checker, Caldril.Diagnostics.Diagnostic error)
    {
        if (op.Kind != OpKind.View || op.At.File == null || !sources.TryGetValue(op.At.File, out var index))
            return error;
        Node site = layout.Files[index].File;
        while (site.Children.FirstOrDefault(child => child.Pos <= op.At.Start && child.End >= op.At.End) is { } inner)
            site = inner;
        if (spans.Start(site) != op.At.Start || site.End != op.At.End) return error;
        var value = SkipParentheses(site);
        var outer = site;
        var path = "";
        while (outer.Parent is { } parent)
        {
            if (parent.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment &&
                parent.NameSlot is { Kind: Kind.Identifier or Kind.StringLiteral } name)
                path = (name.Kind == Kind.Identifier ? "." + name.Text : "[" + spans.Text(name) + "]") + path;
            else if (parent.Kind == Kind.ArrayLiteralExpression) path = "[]" + path;
            else if (parent.Kind is not (Kind.ObjectLiteralExpression or Kind.ParenthesizedExpression)) break;
            outer = parent;
        }
        if (path.Length == 0 || !IsExpressionNode(outer)) return error;
        Type? json = null;
        for (var at = site; at != null; at = at.Parent)
        {
            if (IsExpressionNode(at) && checker.GetContextualTypeOf(at) is { } context &&
                (json = JsonType(checker, context)) != null) break;
            if (at == outer) break;
        }
        if (json == null) return error;

        // Only step inside an unambiguous, single-field literal. An arbitrary
        // callback can have several unrelated return sites.
        if (value is { Kind: Kind.CallExpression, ExpressionSlot: { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "map" },
            ArgumentsList: [{ Kind: Kind.ArrowFunction, BodySlot: { } body }] } &&
            checker.GetResolvedSignatureAt(value)?.Declaration?.Symbol() is { Parent.Name: "Array" or "ReadonlyArray" } method && Builtin(method))
        {
            if (body is { Kind: Kind.Block, StatementsList: [{ Kind: Kind.ReturnStatement, ExpressionSlot: { } returned }] }) body = returned;
            if (SkipParentheses(body) is { Kind: Kind.ObjectLiteralExpression, PropertiesList: [{ Kind: Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment, NameSlot: { Kind: Kind.Identifier } key } property] })
            {
                var field = SkipParentheses(property.InitializerSlot ?? key);
                if (field.Kind == Kind.Identifier && checker.IsArrayType(checker.GetTypeAtLocation(field)))
                {
                    value = field;
                    path += "[]." + key.Text;
                }
            }
        }
        if (value.Kind != Kind.Identifier) return error;
        var type = checker.GetTypeAtLocation(value);
        var note = new DiagnosticNote(spans.Of(value),
            $"A value of type '{checker.TypeToString(type)}' cannot be stored as 'JsonValue' at '{path.TrimStart('.')}'.");
        var fixes = error.Fixes;
        if (checker.IsArrayType(type) && checker.GetTypeArguments(type) is [var element] &&
            checker.IsTypeAssignableTo(element, json) && !checker.IsTypeAssignableTo(json, element) &&
            !fixes.Any(fix => fix.Name == RepairNames.Copy))
        {
            var name = spans.Text(value);
            var copy = (value.Parent?.Kind == Kind.ShorthandPropertyAssignment ? name + ": " : "") + "[..." + name + "]";
            fixes = fixes.Insert(0, new("Copy the elements into a fresh array.", [new(note.Span, copy)]) { Name = RepairNames.Copy });
        }
        return error with { Notes = error.Notes.Add(note), Fixes = fixes };
    }

    // spec: CMP-DRIVER-009(1). TS2348 is a call of a construct-only value.
    internal static ImmutableArray<DiagnosticFix> Construct(SourceFile file, int position, Findings.SourceSpans spans)
    {
        Node at = file;
        while (at.Children.FirstOrDefault(child => child.Pos <= position && position < child.End) is { } inner)
            at = inner;
        if (FindAncestor(at, static node => node.Kind == Kind.CallExpression) is not { ExpressionSlot: { } callee } call ||
            (call.Flags & NodeFlags.OptionalChain) != 0 || spans.Start(callee) != position) return [];
        var target = spans.Of(callee);
        var edit = callee.Kind is Kind.Identifier or Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.ParenthesizedExpression
            ? new DiagnosticEdit(target with { Length = 0 }, "new ")
            : new DiagnosticEdit(target, $"new ({spans.Text(callee)})");
        return [new("Insert 'new'.", [edit]) { Name = RepairNames.InsertNew }];
    }

    private AnnotationRepairs Annotations(Checker checker) => new(checker, spans, checker.GetTypeAtLocation,
        value => checker.GetSymbolAtLocationOf(value) is { } symbol && (symbol.Flags & SymbolFlags.Alias) != 0
            ? checker.ResolveAlias(symbol) : checker.GetSymbolAtLocationOf(value),
        file => layout.Files.Any(input => input.File == file),
        type => checker.IsReadonlyArrayType(type) || type is TypeReference { TargetType: TupleType { Readonly: true } });

    private VariableRepairs? variablesForRepair;

    internal ImmutableArray<DiagnosticFix> VariableFixes(Node list, Checker checker) =>
        (variablesForRepair ??= new(checker.GetSymbolAtLocationOf, spans)).Of(list);

    // spec: CMP-DRIVER-009(1,2), CMP-HIL-001(2). Attach edits to the actual refusal.
    internal ImmutableArray<DiagnosticFix> Repairs(Op op, string ban, Checking.Checker checker)
    {
        if (ban is not ("`var`, labels and `debugger`" or "String.prototype.substr" or "`==` and `!=`" or
            "`||` on a text or a number" or "one object, two writable types" or
            "one object, written as another type" or "a method given what it does not take" or
            "a base chosen at run time")) return [];
        if (op.At.File == null || !sources.TryGetValue(op.At.File, out var index)) return [];
        Node node = layout.Files[index].File;
        while (node.Children.FirstOrDefault(child => child.Pos <= op.At.Start && child.End >= op.At.End) is { } inner)
            node = inner;
        if (op.Kind == OpKind.Declare && node.Parent is { Kind: Kind.VariableDeclaration } declaration)
            node = declaration;
        if (spans.Start(node) != op.At.Start || node.End != op.At.End) return [];

        // spec: CMP-HIL-014(7). Only null has a clause that can simply be removed.
        if (op.Kind == OpKind.Class && node.HeritageClausesList?.FirstOrDefault(item => item.OperatorKind == Kind.ExtendsKeyword)
                is { TypesList: [{ ExpressionSlot: { } parent }] } clause && SkipParentheses(parent).Kind == Kind.NullKeyword)
            return [new("Remove the 'extends' clause.", [new(spans.Of(clause), "")]) { Name = RepairNames.RemoveExtends }];

        // spec: CMP-DRIVER-009(2). Reuse the level's contextual type and declaration bindings.
        if (op.Kind == OpKind.View && checker.GetContextualTypeOf(node) is { } target)
        {
            var annotations = Annotations(checker).Of(node, target);
            // A fresh JSON array breaks the alias. It can only be a suggestion.
            if (target.Alias?.Symbol.Name == "JsonValue" && node.Kind == Kind.Identifier &&
                checker.IsArrayType(checker.GetTypeAtLocation(node)))
                return [new("Copy the elements into a fresh array.", [new(spans.Of(node), $"{spans.Text(node)}.map<JsonValue>(value => value)")])
                    { Name = RepairNames.Copy }, .. annotations];
            return annotations;
        }
        if (op.Kind == OpKind.Declare && node.Parent is { Kind: Kind.VariableDeclarationList } list &&
            list.DeclarationsList is [var first, ..] && first == node && (list.Flags & NodeFlags.BlockScoped) == 0)
            return VariableFixes(list, checker);
        if (op.Kind == OpKind.LooselySame && node.Kind == Kind.BinaryExpression &&
            node.OperatorTokenSlot?.Kind is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken)
        {
            var left = op.Operands[0].TypeOf.Kinds;
            return [ConditionRepairs.StrictEquality(node, spans) with
            {
                PreservesMeaning = HilAlternatives.StrictEquality(left, op.Operands[1].TypeOf.Kinds),
            }];
        }
        if (op.Kind == OpKind.Truth && node.Parent is { Kind: Kind.BinaryExpression,
            OperatorTokenSlot: { Kind: Kind.BarBarToken } token, RightSlot: { } right } join && join.LeftSlot == node)
        {
            var fixes = ImmutableArray.CreateBuilder<DiagnosticFix>();
            // Only repeat a local read. A property may run a getter each time.
            if (node.Kind == Kind.Identifier && checker.GetSymbolAtLocationOf(node)?.ValueDeclaration is
                { Kind: Kind.VariableDeclaration or Kind.Parameter } local &&
                GetSourceFileOfNode(local) is { IsDeclarationFile: false })
            {
                var name = spans.Text(node);
                fixes.Add(new("Choose the result with a conditional expression.",
                    [new(spans.Of(join), $"({name} ? {name} : {spans.Text(right)})")])
                    { Name = RepairNames.Truthy, PreservesMeaning = true });
            }
            fixes.Add(new("Take the default only where the value is absent.", [new(spans.Of(token), "??")])
                { Name = RepairNames.Nullish });
            return fixes.ToImmutable();
        }
        if (ban == "String.prototype.substr" && node is { Kind: Kind.CallExpression,
            ExpressionSlot: { Kind: Kind.PropertyAccessExpression, NameSlot: { Text: "substr" } nameNode } })
        {
            var rename = new DiagnosticEdit(spans.Of(nameNode), "slice");
            if (node.ArgumentsList is [] or [{ Kind: not Kind.SpreadElement }])
                return [new("Use 'slice'.", [rename]) { Name = RepairNames.SubstrSlice, PreservesMeaning = true }];
            if (node.ArgumentsList is [var start, var length] && start.Kind is Kind.Identifier or Kind.NumericLiteral &&
                length.Kind != Kind.SpreadElement)
            {
                var count = spans.Text(length);
                if (length.Kind is not (Kind.Identifier or Kind.NumericLiteral or Kind.ParenthesizedExpression))
                    count = $"({count})";
                return [new("Use 'slice(start, start + length)'.",
                    [rename, new(spans.Of(length), $"{spans.Text(start)} + {count}")])
                    {
                        Name = RepairNames.SubstrSlice,
                        // Fractions truncate separately and negative offsets count from the end.
                        PreservesMeaning = Natural(start) && Natural(length),
                    }];
            }
        }
        return [];

        bool Natural(Node value) => value.Kind == Kind.NumericLiteral && spans.Text(value).All(char.IsAsciiDigit);
    }
}
