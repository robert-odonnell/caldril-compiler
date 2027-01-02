using System.Globalization;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal Action<SourceFile>? BeforeBinding { get; init; }

    // spec: CMP-HIL-006(39,40). A fresh check keeps the original text and
    // source coordinates. Never edit an already bound tree or a dependency.
    internal Action<SourceFile>? AlternativeBindings(TypeScriptAnalysis analysis)
    {
        if (project.MainFile == null || project.Files.Length != 1 || analysis.LimitExceeded ||
            analysis.Diagnostics.Items.Any(d => d.IsError && d.ExternalCode is not ("TS2339" or "TS2454")) ||
            analysis.ProjectFiles.First() is not { StatementsList: { } statements } source) return null;
        var checker = analysis.Language;
        for (var i = 0; i < statements.Count; i++)
        {
            CompilationBudget.Checkpoint();
            if (statements[i] is { Kind: Kind.VariableStatement, DeclarationListSlot: { DeclarationsList:
                    [{ TypeSlot: null, NameSlot: { Kind: Kind.Identifier } alias, InitializerSlot:
                        { Kind: Kind.ConditionalExpression, ConditionSlot.Kind: Kind.TrueKeyword or Kind.FalseKeyword,
                          WhenTrueSlot: { Kind: Kind.Identifier } left, WhenFalseSlot: { Kind: Kind.Identifier } right } choice }] } list } &&
                (list.Flags & NodeFlags.BlockScoped) == NodeFlags.Const && i + 1 < statements.Count &&
                statements[i + 1] is { Kind: Kind.ClassDeclaration, NameSlot: { } derived } &&
                statements[i + 1].HeritageClausesList?.FirstOrDefault(c => c.OperatorKind == Kind.ExtendsKeyword) is
                    { TypesList: [{ ExpressionSlot: { Kind: Kind.Identifier } parent }] } &&
                parent.Text == alias.Text && LocalClass(left, list.Pos) && LocalClass(right, list.Pos) &&
                Compatible("TS2339", node => node.Parent is { Kind: Kind.PropertyAccessExpression,
                    ExpressionSlot: { Kind: Kind.NewExpression, ExpressionSlot: { Kind: Kind.Identifier } name } } &&
                    checker.GetSymbolAtLocationOf(name) == checker.GetSymbolAtLocationOf(derived)))
            {
                var takeLeft = choice.ConditionSlot.Kind == Kind.TrueKeyword;
                return file =>
                {
                    var declaration = file.StatementsList![i].DeclarationListSlot!.DeclarationsList![0];
                    var conditional = declaration.InitializerSlot!;
                    var selected = (takeLeft ? conditional.WhenTrueSlot : conditional.WhenFalseSlot)!;
                    var children = declaration.Children;
                    children[children.IndexOf(conditional)] = declaration.InitializerSlot = selected;
                    selected.Parent = declaration;
                };
            }
            if ((RewriteLevel >= 3 || analysis.Diagnostics.HasErrors) && LoopOf(statements[i]) is { Kind: Kind.ForStatement,
                    StatementSlot: { Kind: Kind.Block, StatementsList: [{ Kind: Kind.ForStatement } inner, ..] },
                    ConditionSlot: { Kind: Kind.BinaryExpression, LeftSlot: { Kind: Kind.Identifier } tested,
                        OperatorTokenSlot: { } comparison, RightSlot: { Kind: Kind.NumericLiteral } bound } } outer &&
                Counter(outer) is { } index && Counter(inner) is { } nested && index.Text != nested.Text &&
                tested.Text == index.Text && Enters(index.Parent!.InitializerSlot!, comparison.Kind, bound) &&
                Compatible("TS2454", node => node.Pos >= outer.End && node.Kind == Kind.Identifier &&
                    checker.GetSymbolAtLocationOf(node) == checker.GetSymbolAtLocationOf(nested)))
                return file => LiftCounters(file, i);
        }
        return null;

        bool LocalClass(Node name, int before) => checker.GetSymbolAtLocationOf(name)?.Declarations is
            [{ Kind: Kind.ClassDeclaration, Parent: { } owner } type] && owner == source && type.End <= before;

        Node? Counter(Node loop)
        {
            if (loop.InitializerSlot is not { Kind: Kind.VariableDeclarationList, DeclarationsList:
                    [{ TypeSlot: null, PostfixTokenSlot: null, NameSlot: { Kind: Kind.Identifier } name,
                        InitializerSlot.Kind: Kind.NumericLiteral } declaration] } list ||
                (list.Flags & NodeFlags.BlockScoped) != 0 ||
                checker.GetSymbolAtLocationOf(name)?.Declarations is not [var only] || only != declaration)
                return null;
            // No read in the old hoisted part, import cycle or exported
            // binding may observe a new temporal dead zone.
            Stack<Node> pending = new([source]);
            while (pending.TryPop(out var node))
            {
                CompilationBudget.Checkpoint();
                if (node.Kind is Kind.ImportDeclaration or Kind.ExportAssignment ||
                    node.Kind == Kind.ExportDeclaration && node.ExportClauseSlot?.ElementsList is not [] ||
                    node.Kind == Kind.Identifier && node.Text == name.Text && node.Pos < name.Pos) return null;
                foreach (var child in node.Children) pending.Push(child);
            }
            return name;
        }

        bool Compatible(string code, Func<Node, bool> proved)
        {
            foreach (var error in analysis.Diagnostics.Items.Where(d => d.IsError))
            {
                if (error.ExternalCode != code || error.Span.Source.Value != 1) return false;
                Node node = source;
                while (node.Children.FirstOrDefault(child => child.Pos <= error.Span.Start &&
                    error.Span.Start < child.End) is { } child) node = child;
                if (spans.Start(node) != error.Span.Start || !proved(node)) return false;
            }
            return true;
        }
    }

    private static Node LoopOf(Node statement) =>
        statement.Kind == Kind.LabeledStatement ? statement.StatementSlot! : statement;

    private static bool Enters(Node start, Kind comparison, Node bound) =>
        int.TryParse(start.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var first) &&
        int.TryParse(bound.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var last) &&
        comparison switch
        {
            Kind.LessThanToken => first < last, Kind.LessThanEqualsToken => first <= last,
            Kind.GreaterThanToken => first > last, Kind.GreaterThanEqualsToken => first >= last,
            _ => false,
        };

    // Keep one binding outside both loops. The inner initializer is a
    // literal, so it can also initialize the shared slot before the first
    // test. Reset it at each actual entry, including on labelled continue.
    private static void LiftCounters(SourceFile source, int position)
    {
        var statements = source.StatementsList!;
        var outer = LoopOf(statements[position]);
        var inner = outer.StatementSlot!.StatementsList![0];
        var first = outer.InitializerSlot!;
        var second = inner.InitializerSlot!;
        outer.Children.Remove(first);
        outer.InitializerSlot = null;
        var declaration = second.DeclarationsList![0];
        var name = declaration.NameSlot!;
        var initial = declaration.InitializerSlot!;
        var reset = new Node(Kind.BinaryExpression, name.Pos, initial.End) { Parent = inner };
        reset.LeftSlot = new(name.Kind, name.Pos, name.End) { Parent = reset, Text = name.Text };
        reset.OperatorTokenSlot = new(Kind.EqualsToken, name.End, initial.Pos) { Parent = reset };
        reset.RightSlot = new(initial.Kind, initial.Pos, initial.End) { Parent = reset, Text = initial.Text };
        reset.Children.AddRange([reset.LeftSlot, reset.OperatorTokenSlot, reset.RightSlot]);
        var body = inner.Children;
        body[body.IndexOf(second)] = inner.InitializerSlot = reset;
        Node[] locals = [Outside(first), Outside(second)];
        source.Children.InsertRange(source.Children.IndexOf(statements[position]), locals);
        statements.InsertRange(position, locals);

        Node Outside(Node list)
        {
            var statement = new Node(Kind.VariableStatement, list.Pos, list.End) { Parent = source, DeclarationListSlot = list };
            list.Flags |= NodeFlags.Let;
            list.Parent = statement;
            statement.Children.Add(list);
            return statement;
        }
    }
}
