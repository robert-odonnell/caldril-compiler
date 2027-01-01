using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Function = Caldril.Hil.Function;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

// Whether a function's HIL does what its source does, each thing once and in the order JavaScript has. It walks the
// source a second time by the rules of the language, writes down every read, write, call, operator and value made, and
// holds the HIL against that list by the span each step is from. It shares no code with the lowering, and cannot see
// that a step in its right place means the wrong thing.
//
// Nothing the source does may be left for later where anything runs in between, and reading a member counts as running
// something, for it can be an accessor. So the function of a call, what a spread gives and the text of a part of a template
// are steps of their own there, and may be left to the call, the object or the text only where nothing comes between.
internal sealed class HilOrder(Func<Node, Caldril.Hil.Place> at, Func<Node, bool> isName, Func<Node, bool> isInNamespace, Func<Node, bool> factoryExport, Func<Node, bool> mayBeObject, Func<Node, bool> namespaceObject, bool isExperimental, bool isDefined)
{
    private enum Act { Read, Put, Call, New, Operate, Compare, Test, Text, Make, Wait, Leave, Delete }

    // MayBeAbsent: the HIL need not have it. Lookup: the member that a call takes its function from.
    private readonly record struct Step(Act Act, Node Node, bool MayBeAbsent = false, Node? Lookup = null);

    private readonly List<Step> steps = [];
    // How many of them can run code, or can tell when they are done. Making a value cannot.
    private int running;
    private int quiet;

    internal string? Check(Function function, Node source, bool isStatic)
    {
        steps.Clear();
        quiet = running = 0;
        Whole(source, function.Kind, isStatic);
        List<Op> does = [.. Program.Walk(function.Body).Where(static op => ActOf(op) is not null && op.Detail != Op.Added)];
        if (Program.Walk(function.Body).Any(static op => op.Kind == OpKind.Unsupported)) return null;
        var next = 0;
        Dictionary<Node, Op> read = [];
        foreach (var step in steps)
        {
            var place = at(step.Node);
            // A name of the library or of a package is taken where it is used, and is no step of its own.
            var found = next;
            while (found < does.Count && IsName(does[found]) && !(step.Act == Act.Read && does[found].At == place)) found++;
            if (found < does.Count && ActOf(does[found]) == step.Act && does[found].At == place)
            {
                var op = does[found];
                next = found + 1;
                if (step.Act == Act.Read) read[step.Node] = op;
                if (step.Lookup is not { } callee) continue;
                if (op.Operands.Count == 0) return $"the call at {place} has no object, and {at(callee)} is a member of one";
                if (read.TryGetValue(callee, out var taken))
                {
                    if (!Is(op.Held ?? (op.Target as Target.Value)?.Held, taken.Result!)) return $"the call at {place} does not run the function that is read for it at {at(callee)}";
                }
                else if (op.Target is not (Target.Library or Target.OneOf)) return $"the call at {place} does not say when it reads the function at {at(callee)}, which could be any";
                continue;
            }
            if (step.MayBeAbsent) continue;
            return found < does.Count ? $"{Say(step.Act)} at {place} should be next, and there is {Say(ActOf(does[found])!.Value)} at {does[found].At}" : $"{Say(step.Act)} at {place} is missing";
        }
        // Whether it is that value, whatever the program says of its type, or what one side of a chain gives.
        bool Is(Operand? value, Operand.Temp wanted) => value == wanted || value is Operand.Temp temp && Program.Walk(function.Body).FirstOrDefault(op => op.Result == temp) switch
        {
            { Kind: OpKind.Claim or OpKind.Narrow } said => Is(said.Operands[0], wanted),
            { Kind: OpKind.If } chosen => chosen.Regions.Any(region => region.Body is [.., { Kind: OpKind.Give } give] && Is(give.Operands[0], wanted)),
            _ => false,
        };

        while (next < does.Count && IsName(does[next])) next++;
        return next < does.Count ? $"{Say(ActOf(does[next])!.Value)} at {does[next].At} is not in the source, or is there again" : null;
    }

    // A name that is no variable: one of the host, or what an import takes from a CommonJS module.
    private static bool IsName(Op op) => op.Request != null || op.Kind == OpKind.Global || op is { Kind: OpKind.Read, Operands: [Operand.Whole { IsNames: true }] };

    private static string Say(Act act) => act switch
    {
        Act.Read => "a read", Act.Put => "a write", Act.Call => "a call", Act.New => "a `new`", Act.Operate => "an operator", Act.Compare => "a comparison", Act.Test => "a test",
        Act.Text => "a text", Act.Make => "a value made", Act.Wait => "an await or yield", Act.Leave => "a return, throw or break", _ => "a delete",
    };

    private static Act? ActOf(Op op) => op.Kind switch
    {
        OpKind.Read or OpKind.ReadAt or OpKind.ReadAccessor => Act.Read,
        OpKind.Import when op.Request != null => Act.Read,
        OpKind.Global => Act.Read,
        // A compile-time intrinsic binding declares and initializes its name in one step.
        OpKind.Declare when op.Detail == "intrinsic" => Act.Put,
        OpKind.Write or OpKind.WriteAt or OpKind.WriteAccessor or OpKind.Store => Act.Put,
        OpKind.Call when op.Detail == "conversion" => Act.Text,
        OpKind.Key => Act.Text,
        OpKind.Items when op.Name == "all now" => Act.Make,
        OpKind.Call or OpKind.CallSuper or OpKind.CallTagged or OpKind.Import or OpKind.Isolate => Act.Call,
        OpKind.New => Act.New,
        OpKind.Binary => Act.Operate,
        OpKind.Same or OpKind.LooselySame => Act.Compare,
        OpKind.InstanceOf or OpKind.Has or OpKind.TypeOf => Act.Test,
        OpKind.Text => Act.Text,
        OpKind.Object or OpKind.Array or OpKind.Function or OpKind.Class or OpKind.Element or OpKind.Regex => Act.Make,
        OpKind.Await or OpKind.Yield or OpKind.YieldAll => Act.Wait,
        OpKind.Return or OpKind.Throw or OpKind.Break or OpKind.Continue => Act.Leave,
        OpKind.Delete => Act.Delete,
        _ => null,
    };

    private void Does(Act act, Node node, bool mayBeAbsent = false, Node? lookup = null)
    {
        if (act != Act.Make && !mayBeAbsent) running++;
        steps.Add(new(act, node, mayBeAbsent || quiet > 0 && act is Act.Read or Act.Operate or Act.Compare or Act.Text, lookup));
    }

    // A step that what follows it can do in its place, unless anything runs before that.
    private (int Step, int Running) Leaves(Act act, Node node)
    {
        Does(act, node, mayBeAbsent: true);
        return (steps.Count - 1, running);
    }

    private void Settle((int Step, int Running) left)
    {
        if (running > left.Running && quiet == 0) steps[left.Step] = steps[left.Step] with { MayBeAbsent = false };
    }

    // The parts of an object, an array, a call or JSX. A spread takes what there is before the next part is worked out.
    private void Parts(IReadOnlyList<Node> parts, Action<Node> value)
    {
        List<(int, int)> spreads = [];
        foreach (var part in parts)
        {
            value(part);
            if (part.Kind is Kind.SpreadElement or Kind.SpreadAssignment or Kind.JsxSpreadAttribute || part is { Kind: Kind.JsxExpression, DotDotDotTokenSlot: not null }) spreads.Add(Leaves(Act.Make, part));
        }
        spreads.ForEach(Settle);
        // Those that are left are taken by the whole, and that runs whatever code gives them.
        if (spreads.Count > 0) running++;
    }

    // ---- functions ---------------------------------------------------------------------------

    private void Whole(Node source, FunctionKind kind, bool isStatic)
    {
        if (source is SourceFile file)
        {
            Statements(file.Statements());
            return;
        }
        if (kind is FunctionKind.Fields or FunctionKind.Static)
        {
            if (!isStatic && isDefined)
                foreach (var parameter in FieldsIn(source)) Does(Act.Put, parameter);
            foreach (var member in source.Members())
                if (member.Kind == Kind.ClassStaticBlockDeclaration && isStatic)
                    Statements(member.BodySlot!.Statements());
                else if (member.Kind == Kind.PropertyDeclaration && HasSyntacticModifier(member, ModifierFlags.Static) == isStatic && IsMade(member))
                {
                    if (member.InitializerSlot is { } initial) Value(initial);
                    Does(Act.Put, member);
                }
            return;
        }
        var isEarly = HilBuilder.UsesLater(source);
        foreach (var parameter in source.Parameters())
        {
            var name = parameter.NameSlot!;
            if (name is { Kind: Kind.Identifier, Text: "this" }) continue;
            if (parameter.InitializerSlot is { } initial) Value(initial);
            if (isEarly || name.Kind != Kind.Identifier) Bind(name);
            else if (parameter.InitializerSlot is not null) Does(Act.Put, parameter);
        }
        if (source.BodySlot is not { } body) return;
        // Parameters that are fields, and all the other fields where those come after them.
        (super, constructor) = (null, null);
        if (source.Kind == Kind.Constructor && FieldsIn(source.Parent!).Any())
        {
            constructor = source;
            super = source.Parent!.HeritageClausesList?.Any(static clause => clause.OperatorKind == Kind.ExtendsKeyword) == true ? SuperIn(body) : null;
            if (super is null) Fills();
        }
        // Where a parameter has an expression, a `var` of the body with the name of a parameter is another variable, and gets its value.
        if (source.Parameters().Any(static parameter => IsWorkedOut(parameter)))
        {
            HashSet<string> declared = [];
            Vars(body, declared);
            foreach (var name in source.Parameters().SelectMany(static parameter => Leaves(parameter.NameSlot!)).Where(name => declared.Contains(name.Text))) Does(Act.Put, name);
        }
        if (body.Kind == Kind.Block)
            Statements(body.Statements());
        else
        {
            Value(body);
            Does(Act.Leave, body);
        }
    }

    private Node? super, constructor;

    private void Fills()
    {
        foreach (var parameter in FieldsIn(constructor!.Parent!)) Does(Act.Put, parameter);
        if (!isDefined && constructor.Parent!.Members().Any(member => IsMade(member) && !HasSyntacticModifier(member, ModifierFlags.Static))) Does(Act.Call, constructor);
    }

    private static Node? SuperIn(Node block)
    {
        foreach (var statement in block.Statements())
            if (statement is { Kind: Kind.ExpressionStatement, ExpressionSlot: { } said } && SkipParentheses(said) is { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.SuperKeyword }) return statement;
            else if (statement.Kind == Kind.TryStatement && SuperIn(statement.BodySlot ?? statement.Children[0]) is { } inner) return inner;
        return null;
    }

    private static IEnumerable<Node> FieldsIn(Node @class) => (@class.Members().FirstOrDefault(static member => member.Kind == Kind.Constructor && member.BodySlot is not null)?.Parameters() ?? [])
        .Where(static parameter => HasSyntacticModifier(parameter, ModifierFlags.ParameterPropertyModifier));

    // By `useDefineForClassFields` a field is made with a value or without one.
    private bool IsMade(Node member) => member.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(member, ModifierFlags.Ambient | ModifierFlags.Abstract) &&
        (isDefined || member.InitializerSlot is not null || member.NameSlot is { Kind: Kind.PrivateIdentifier } || HasSyntacticModifier(member, ModifierFlags.Accessor));

    private static bool IsWorkedOut(Node node) => node.InitializerSlot is not null || node.PropertyNameSlot is { Kind: Kind.ComputedPropertyName } || node.NameSlot is { ElementsList: { } parts } && parts.Any(IsWorkedOut);

    private static IEnumerable<Node> Leaves(Node name) => name.Kind == Kind.Identifier ? [name] : (name.ElementsList ?? []).Where(static part => part.NameSlot is not null).SelectMany(static part => Leaves(part.NameSlot!));

    // The names of `var` in it, but for those in functions inside.
    private static void Vars(Node node, HashSet<string> into)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Kind == Kind.VariableDeclarationList && (node.Flags & NodeFlags.BlockScoped) == 0)
            into.UnionWith((node.DeclarationsList ?? []).SelectMany(static one => Leaves(one.NameSlot!)).Select(static name => name.Text));
        foreach (var child in node.Children)
            if (!IsFunctionLikeDeclaration(child) && !IsClassLike(child)) Vars(child, into);
    }

    // ---- statements --------------------------------------------------------------------------

    private void Statements(IReadOnlyList<Node> statements)
    {
        Declared(statements);
        foreach (var statement in statements) Statement(statement);
    }

    // The functions that a block declares are made first, but for those of a file, which are there before. One whose name gets
    // another value later is put in a variable.
    private void Declared(IEnumerable<Node> statements)
    {
        foreach (var declared in statements.Where(static one => one is { Kind: Kind.FunctionDeclaration, BodySlot: not null }))
        {
            Does(Act.Make, declared, mayBeAbsent: declared.Parent!.Kind is Kind.SourceFile or Kind.ModuleBlock);
            Does(Act.Put, declared, mayBeAbsent: true);
        }
    }

    private void Statement(Node? node)
    {
        if (node is null) return;
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.VariableStatement: if (!HasSyntacticModifier(node, ModifierFlags.Ambient)) Variables(node.DeclarationListSlot!); break;
            case Kind.VariableDeclarationList: Variables(node); break;
            case Kind.ExpressionStatement:
                Value(node.ExpressionSlot!);
                if (node == super) Fills();
                break;
            case Kind.Block or Kind.ModuleBlock: Statements(node.Statements()); break;
            case Kind.IfStatement: Value(node.ExpressionSlot!); Statement(node.StatementSlot); Statement(node.ElseStatementSlot); break;
            case Kind.WhileStatement or Kind.WithStatement: Value(node.ExpressionSlot!); Statement(node.StatementSlot); break;
            case Kind.DoStatement: Statement(node.StatementSlot); Value(node.ExpressionSlot!); break;
            case Kind.ForStatement:
                if (node.InitializerSlot is { } first)
                    if (first.Kind == Kind.VariableDeclarationList) Variables(first);
                    else Value(first);
                if (node.ConditionSlot is { } test) Value(test);
                Statement(node.StatementSlot);
                if (node.IncrementorSlot is { } step) Value(step);
                break;
            case Kind.ForOfStatement or Kind.ForInStatement:
                Value(node.ExpressionSlot!);
                var target = node.InitializerSlot!;
                if (target.Kind == Kind.VariableDeclarationList)
                {
                    if (target.DeclarationsList is [var declared, ..]) Bind(declared.NameSlot!);
                }
                else Assigned(target, null, target);
                Statement(node.StatementSlot);
                break;
            case Kind.ReturnStatement or Kind.ThrowStatement:
                if (node.ExpressionSlot is { } given) Value(given);
                Does(Act.Leave, node);
                break;
            case Kind.BreakStatement or Kind.ContinueStatement: Does(Act.Leave, node); break;
            case Kind.LabeledStatement: Statement(node.StatementSlot); break;
            case Kind.SwitchStatement:
                Value(node.ExpressionSlot!);
                var clauses = node.Children.FirstOrDefault(static child => child.Kind == Kind.CaseBlock)?.ClausesList ?? [];
                Declared(clauses.SelectMany(static clause => clause.Statements()));
                foreach (var clause in clauses)
                {
                    if (clause.ExpressionSlot is { } on) Value(on);
                    foreach (var inner in clause.Statements()) Statement(inner);
                }
                break;
            case Kind.TryStatement:
                Statement(node.BodySlot ?? node.Children[0]);
                if (node.CatchClauseSlot is { } caught)
                {
                    if (caught.VariableDeclarationSlot is { } thrown) Bind(thrown.NameSlot!);
                    Statement(caught.BodySlot ?? caught.Children[^1]);
                }
                Statement(node.FinallyBlockSlot);
                break;
            case Kind.ClassDeclaration: if (!HasSyntacticModifier(node, ModifierFlags.Ambient)) Class(node); break;
            case Kind.EnumDeclaration:
                if (!HasSyntacticModifier(node, ModifierFlags.Ambient))
                    foreach (var member in node.Children.Where(static child => child.Kind == Kind.EnumMember && child.InitializerSlot is not null)) Quietly(() => Value(member.InitializerSlot!));
                break;
            case Kind.ModuleDeclaration:
                if (HasSyntacticModifier(node, ModifierFlags.Ambient)) break;
                if (namespaceObject(node)) Does(Act.Make, node);
                Statement(node.BodySlot);
                break;
            case Kind.ExportAssignment when !factoryExport(node): Value(node.ExpressionSlot!); Does(Act.Put, node); break;
        }
    }

    private void Quietly(Action walk)
    {
        quiet++;
        walk();
        quiet--;
    }

    private void Variables(Node list)
    {
        foreach (var declared in list.DeclarationsList ?? [])
        {
            if (declared.InitializerSlot is { } initial) Value(initial);
            if (declared.NameSlot!.Kind != Kind.Identifier) Bind(declared.NameSlot);
            else if (declared.InitializerSlot is not null) Does(Act.Put, declared);
        }
    }

    // ---- patterns ----------------------------------------------------------------------------

    private void Bind(Node name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (name.Kind == Kind.Identifier)
        {
            Does(Act.Put, name);
            return;
        }
        foreach (var element in name.ElementsList ?? [])
        {
            if (element.NameSlot is null)
            {
                // `[, b]`: the first item is taken all the same.
                if (name.Kind == Kind.ArrayBindingPattern) Does(Act.Read, element);
                continue;
            }
            if (element.PropertyNameSlot is { } key) Key(key);
            if (name.Kind != Kind.ObjectBindingPattern || element.DotDotDotTokenSlot is null) Does(Act.Read, element);
            if (element.InitializerSlot is { } initial) Value(initial);
            Bind(element.NameSlot);
        }
    }

    // `target = ...` inside a pattern. What the target is part of is worked out first, then the value is taken.
    private void Assigned(Node target, Node? takenAt, Node puts)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        target = SkipParentheses(target);
        Node? initial = null;
        if (target is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken })
            (target, initial) = (SkipParentheses(target.LeftSlot!), target.RightSlot!);
        var isPattern = target.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression;
        if (!isPattern) Part(target);
        if (takenAt is not null) Does(Act.Read, takenAt);
        if (initial is not null) Value(initial);
        if (!isPattern)
        {
            Does(Act.Put, puts == takenAt && takenAt?.Kind == Kind.ShorthandPropertyAssignment ? puts : target);
            return;
        }
        Pattern(target);
    }

    private void Pattern(Node target)
    {
        foreach (var element in (target.Kind == Kind.ObjectLiteralExpression ? target.PropertiesList : target.ElementsList) ?? [])
            switch (element.Kind)
            {
                case Kind.OmittedExpression: Does(Act.Read, element); break;
                case Kind.SpreadAssignment: Assigned(element.ExpressionSlot!, null, element.ExpressionSlot!); break;
                case Kind.SpreadElement: Assigned(element.ExpressionSlot!, element, element.ExpressionSlot!); break;
                case Kind.ShorthandPropertyAssignment:
                    Does(Act.Read, element);
                    if (element.ObjectAssignmentInitializerSlot is { } missing) Value(missing);
                    Does(Act.Put, element);
                    break;
                case Kind.PropertyAssignment:
                    Key(element.NameSlot!);
                    Assigned(element.InitializerSlot!, element, element.InitializerSlot!);
                    break;
                default: Assigned(element, element, element); break;
            }
    }

    private void Key(Node name)
    {
        if (name.Kind != Kind.ComputedPropertyName) return;
        Value(name.ExpressionSlot!);
        // An object is made a text here.
        if (mayBeObject(name.ExpressionSlot!)) Does(Act.Text, name.ExpressionSlot!);
    }

    // The object and the key of a place, which are worked out once, before anything is read or written there.
    private void Part(Node target)
    {
        target = Bare(target);
        if (target.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression) Value(target.ExpressionSlot!);
        if (target.Kind == Kind.ElementAccessExpression) Value(target.ArgumentExpression()!);
    }

    private static Node Bare(Node node)
    {
        while (node.Kind is Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.SatisfiesExpression) node = node.ExpressionSlot!;
        return node;
    }

    // ---- expressions -------------------------------------------------------------------------

    private void Value(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ParenthesizedExpression or Kind.SatisfiesExpression or Kind.AsExpression or Kind.TypeAssertionExpression or Kind.NonNullExpression or Kind.PartiallyEmittedExpression or
                Kind.ExpressionWithTypeArguments or Kind.VoidExpression or Kind.SpreadElement:
                Value(node.ExpressionSlot!);
                break;
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression:
                if (isName(node))
                {
                    // `ns.sys.x`: what is before the dot is a name of the same kind.
                    Value(node.ExpressionSlot!);
                    if (node.Kind == Kind.ElementAccessExpression) Value(node.ArgumentExpression()!);
                    Does(Act.Read, node, mayBeAbsent: true);
                    break;
                }
                Value(node.ExpressionSlot!);
                if (node.Kind == Kind.ElementAccessExpression) Value(node.ArgumentExpression()!);
                Does(Act.Read, node);
                break;
            case Kind.CallExpression or Kind.TaggedTemplateExpression: Call(node); break;
            case Kind.NewExpression:
                // `new ns.C()`: a class that is known by its name need not be read.
                if (SkipParentheses(node.ExpressionSlot!) is { Kind: Kind.PropertyAccessExpression } named && isName(named)) Quietly(() => Value(named));
                else Value(node.ExpressionSlot!);
                Parts(node.ArgumentsList ?? [], Value);
                Does(Act.New, node);
                break;
            case Kind.TemplateExpression:
                // An object is made a text before the next value is worked out, and that runs code.
                List<(int, int)> objects = [];
                foreach (var value in node.Children.Skip(1).Select(static span => span.ExpressionSlot!))
                {
                    Value(value);
                    if (mayBeObject(value)) objects.Add(Leaves(Act.Text, value));
                }
                objects.ForEach(Settle);
                Does(Act.Text, node);
                break;
            case Kind.BinaryExpression: Binary(node); break;
            case Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression:
                if (node.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken) Changed(node, node.ExpressionSlot!, null, isWorkedOut: true);
                else
                {
                    Value(node.ExpressionSlot!);
                    // `-o` runs the code that makes a number of o.
                    if (node.OperatorKind != Kind.ExclamationToken && node.ExpressionSlot!.Kind != Kind.NumericLiteral) running++;
                }
                break;
            case Kind.ConditionalExpression: Value(node.ConditionSlot!); Value(node.WhenTrueSlot!); Value(node.WhenFalseSlot!); break;
            case Kind.ObjectLiteralExpression:
                Parts(node.PropertiesList ?? [], property =>
                {
                    if (property.NameSlot is { } name) Key(name);
                    if (property.Kind == Kind.PropertyAssignment) Value(property.InitializerSlot!);
                    if (property.Kind == Kind.SpreadAssignment) Value(property.ExpressionSlot!);
                });
                Does(Act.Make, node);
                break;
            case Kind.ArrayLiteralExpression:
                Parts(node.ElementsList ?? [], Value);
                Does(Act.Make, node);
                break;
            case Kind.FunctionExpression or Kind.ArrowFunction or Kind.RegularExpressionLiteral: Does(Act.Make, node); break;
            case Kind.ClassExpression: Class(node); break;
            case Kind.AwaitExpression: Value(node.ExpressionSlot!); Does(Act.Wait, node); break;
            case Kind.YieldExpression:
                if (node.ExpressionSlot is { } yielded) Value(yielded);
                Does(Act.Wait, node);
                break;
            case Kind.TypeOfExpression: Value(node.ExpressionSlot!); Does(Act.Test, node); break;
            case Kind.DeleteExpression:
                var gone = Bare(node.ExpressionSlot!);
                if (gone.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression) Part(gone);
                else if (gone.Kind != Kind.Identifier) Value(gone);
                if (gone.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.Identifier) Does(Act.Delete, node);
                break;
            case Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxFragment: Element(node); break;
        }
    }

    private void Binary(Node node)
    {
        var (left, right, by) = (node.LeftSlot!, node.RightSlot!, node.OperatorTokenSlot!.Kind);
        switch (by)
        {
            case Kind.EqualsToken when SkipParentheses(left) is { Kind: Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression } pattern:
                Value(right);
                Pattern(pattern);
                return;
            case Kind.EqualsToken:
                Part(left);
                Value(right);
                Does(Act.Put, node);
                return;
            case Kind.AmpersandAmpersandEqualsToken or Kind.BarBarEqualsToken or Kind.QuestionQuestionEqualsToken: Changed(node, left, right, isWorkedOut: false); return;
            case >= Kind.PlusEqualsToken and <= Kind.CaretEqualsToken: Changed(node, left, right, isWorkedOut: true); return;
        }
        if (left.Kind != Kind.PrivateIdentifier) Value(left);
        Value(right);
        switch (by)
        {
            case Kind.CommaToken or Kind.AmpersandAmpersandToken or Kind.BarBarToken or Kind.QuestionQuestionToken: break;
            case Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken when IsNothing(left) || IsNothing(right): break;
            case Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken or Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken: Does(Act.Compare, node); break;
            case Kind.InstanceOfKeyword or Kind.InKeyword: Does(Act.Test, node); break;
            default:
                foreach (var side in new[] { left, right }.Where(mayBeObject)) Does(Act.Text, side, mayBeAbsent: true);
                Does(Act.Operate, node);
                break;
        }
    }

    private static bool IsNothing(Node node) => SkipParentheses(node) is { Kind: Kind.NullKeyword } or { Kind: Kind.Identifier, Text: "undefined" };

    // `x += v`, `x++` and `x ??= v`: the place, what is there, the other side, and the new value put there.
    private void Changed(Node node, Node target, Node? by, bool isWorkedOut)
    {
        var written = target;
        target = Bare(target);
        Part(target);
        // The key is made a text once, for the read and the write.
        if (target.Kind == Kind.ElementAccessExpression && mayBeObject(target.ArgumentExpression()!)) Does(Act.Text, target.ArgumentExpression()!);
        if (target.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression) Does(Act.Read, target, mayBeAbsent: isName(target));
        if (by is not null) Value(by);
        if (isWorkedOut)
        {
            if (mayBeObject(written)) Does(Act.Text, written, mayBeAbsent: true);
            if (by is not null && mayBeObject(by)) Does(Act.Text, by, mayBeAbsent: true);
            Does(Act.Operate, node);
        }
        Does(Act.Put, node);
    }

    private void Call(Node node)
    {
        // `o.m!(x)` and `(o.m as F)(x)` call m of o like `o.m(x)`.
        var callee = Bare(node.ExpressionSlot!);
        (int, int)? lookup = null;
        if (callee.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
        {
            Value(callee.ExpressionSlot!);
            if (callee.Kind == Kind.ElementAccessExpression) Value(callee.ArgumentExpression()!);
            // The function is read here, and only then are the arguments worked out. One of a namespace goes by its name.
            if (isInNamespace(callee)) Does(Act.Read, callee, mayBeAbsent: true);
            else lookup = Leaves(Act.Read, callee);
        }
        else if (callee.Kind is not (Kind.SuperKeyword or Kind.ImportKeyword)) Value(callee);
        if (node.Kind == Kind.CallExpression)
            Parts(node.ArgumentsList ?? [], Value);
        else if (node.TemplateSlotNode is { Kind: Kind.TemplateExpression } template)
            foreach (var span in template.Children.Skip(1)) Value(span.ExpressionSlot!);
        if (lookup is { } read) Settle(read);
        Does(Act.Call, node, lookup: lookup is null ? null : callee);
    }

    // By the standard the decorators of a class come first and then what it extends. Those of a member come with its key,
    // member by member. TypeScript's own come after the class, those of its members first and static ones last among them.
    private void Class(Node node)
    {
        if (!isExperimental) Decorators(node);
        if (node.HeritageClausesList?.FirstOrDefault(static clause => clause.OperatorKind == Kind.ExtendsKeyword)?.TypesList?.FirstOrDefault()?.ExpressionSlot is { } extends) Value(extends);
        foreach (var member in node.Members())
        {
            if (!isExperimental && !HasSyntacticModifier(member, ModifierFlags.Abstract | ModifierFlags.Ambient) && member.Kind != Kind.Constructor && (member.Kind == Kind.PropertyDeclaration || member.BodySlot is not null)) Decorators(member);
            if (member.NameSlot is { } name) Key(name);
        }
        Does(Act.Make, node);
        Does(Act.Put, node, mayBeAbsent: true);
        // Its static members run, with the class or on their own: after the standard's decorators, or where a variable has the class.
        running++;
        // Such a variable is there too where the program gives the name another value.
        if (node.Members().Any(member => member.Kind == Kind.ClassStaticBlockDeclaration || IsMade(member) && HasSyntacticModifier(member, ModifierFlags.Static)))
            Does(Act.Call, node, mayBeAbsent: !(!isExperimental && node.Members().Prepend(node).Any(HasDecorators) || node.NameSlot is not null && RunsOften(node)));
        if (!isExperimental || node.Kind != Kind.ClassDeclaration) return;
        List<Node> decorated = [.. node.Members().Where(static member => member.NameSlot is { Kind: not Kind.PrivateIdentifier } && (member.Kind == Kind.PropertyDeclaration || member.BodySlot is not null)).OrderBy(static member => HasSyntacticModifier(member, ModifierFlags.Static))];
        // Only one of a getter and its setter has them, and the parameter's are with that one.
        HashSet<Node> done = [];
        foreach (var member in decorated.Where(static member => HasDecorators(member) || member.Kind == Kind.MethodDeclaration && member.Parameters().Any(HasDecorators)))
        {
            if (!done.Add(member)) continue;
            Decorators(member);
            var other = member.Kind is Kind.GetAccessor or Kind.SetAccessor ? decorated.Find(one => one != member && one.Kind is Kind.GetAccessor or Kind.SetAccessor && one.NameSlot!.Kind != Kind.ComputedPropertyName &&
                one.NameSlot.Text == member.NameSlot!.Text && HasSyntacticModifier(one, ModifierFlags.Static) == HasSyntacticModifier(member, ModifierFlags.Static)) : null;
            if (other is not null) done.Add(other);
            foreach (var parameter in (member.Kind == Kind.GetAccessor ? other : member)?.Parameters() ?? []) Decorators(parameter);
        }
        Decorators(node);
        foreach (var parameter in node.Members().FirstOrDefault(static member => member.Kind == Kind.Constructor && member.BodySlot is not null)?.Parameters() ?? []) Decorators(parameter);
        Does(Act.Put, node, mayBeAbsent: true);
    }

    // Whether a function or a loop is around it, which makes it each time.
    private static bool RunsOften(Node node)
    {
        for (var at = node; at.Parent is { } around; at = around)
        {
            // A decorator is worked out where the class is made.
            if (at.Kind == Kind.Decorator)
                while (!IsClassLike(around)) around = around.Parent!;
            if (around.Kind is Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.WhileStatement or Kind.DoStatement || IsFunctionLikeDeclaration(around) && at.Kind != Kind.ComputedPropertyName ||
                around.Kind == Kind.PropertyDeclaration && !HasSyntacticModifier(around, ModifierFlags.Static) && at == around.InitializerSlot) return true;
        }
        return false;
    }

    private static bool HasDecorators(Node node) => (node.Modifiers() ?? []).Any(static modifier => modifier.Kind == Kind.Decorator);

    private void Decorators(Node node)
    {
        foreach (var decorator in (node.Modifiers() ?? []).Where(static modifier => modifier.Kind == Kind.Decorator)) Value(decorator.ExpressionSlot!);
    }

    private void Element(Node node)
    {
        var opening = node.Kind == Kind.JsxElement ? node.Children[0] : node;
        if (node.Kind != Kind.JsxFragment && opening.ExpressionSlot is { Kind: Kind.PropertyAccessExpression } tag) Value(tag);
        Parts([.. opening.InitializerSlot?.PropertiesList ?? [], .. node.Kind == Kind.JsxSelfClosingElement ? [] : node.ElementsList ?? []], Inner);
        Does(Act.Make, node);
        // The library that JSX goes to makes it, with code of its own.
        running++;

        void Inner(Node part)
        {
            if (part.Kind == Kind.JsxAttribute)
            {
                if (part.InitializerSlot is { } given) Inner(given);
            }
            else if (part.Kind is not (Kind.JsxExpression or Kind.JsxSpreadAttribute)) Value(part);
            else if (part.ExpressionSlot is { } inner) Value(inner);
        }
    }
}
