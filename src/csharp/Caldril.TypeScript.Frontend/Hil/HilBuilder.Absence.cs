using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

// `a[i]` and `m[k]` are undefined where nothing is there, and the type does not say so. That matters only where the
// program goes on as if there were something: not where it deals with undefined itself, and not where a test before
// shows that it is there.
internal sealed partial class HilBuilder
{
    // What a read says of itself where the program deals with its absence.
    internal const string OrAbsent = "or absent";

    // What was shown before a read, as long as nothing in between can undo it. What can is known once the program is. Where a
    // read is here twice, it takes both.
    private readonly List<(Op Op, Past At, Past? Test, HashSet<string> Members, HashSet<Variable> Variables, bool SameBindings)> shown = [];

    // What had run before a condition, or a part of one, was worked out, and before a variable had its first value.
    private Dictionary<Node, Past> asked = [];

    // The variables that only grow, or only shrink, are those that are not here.
    private readonly HashSet<Symbol> shrinks = [], grows = [];

    // Of an assignment to a variable, which way it can go.
    private void Direction(Node name, Symbol symbol)
    {
        var parent = name.Parent!;
        if (parent.Kind is Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression)
            (parent.OperatorKind == Kind.PlusPlusToken ? grows : shrinks).Add(symbol);
        else if (parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.PlusEqualsToken or Kind.MinusEqualsToken } && IsWhole(parent.RightSlot!))
            (parent.OperatorTokenSlot.Kind == Kind.PlusEqualsToken ? grows : shrinks).Add(symbol);
        else
        {
            grows.Add(symbol);
            // spec: CMP-HIL-005(2,6). i = i + k preserves the same lower
            // bound as i += k. In a pattern, the default can be skipped.
            if (parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } && !IsAssignmentTarget(parent))
            {
                var value = SkipParentheses(parent.RightSlot!);
                if (IsWhole(value) || value is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.PlusToken } &&
                    IsWhole(value.RightSlot!) && IsBinding(value.LeftSlot!, symbol)) return;
            }
            shrinks.Add(symbol);
        }
    }

    private static bool IsWhole(Node number) => SkipParentheses(number) is { Kind: Kind.NumericLiteral } literal && literal.Text.All(char.IsAsciiDigit);

    private bool IsBinding(Node node, Symbol symbol) => SkipParentheses(node) is { Kind: Kind.Identifier } name && Named(name) == symbol;

    // Takes from a read what it relies on where it does not matter, and notes what shows that it is so.
    // spec: CMP-HIL-005(1)
    private Op Settled(Op read, Node node)
    {
        const Relies present = Relies.InRange | Relies.KeyPresent;
        // spec: INTRINSIC-014(5)
        // Length proves the slot exists. Only the whole match is certain to have taken part.
        var source = checker.GetNonNullableType(TypeAt(node.ExpressionSlot!));
        if (shapes.IsCaptureTable(source) || read is { Kind: OpKind.ReadAt, Operands: [_, not Operand.Constant { Text: "0" }] } &&
            (IsMatch(source) || source.Symbol is { Name: "RegExpIndicesArray" } indices && IsLibrary(indices)))
            read.Relies |= Relies.LibraryHolds;
        if ((read.Relies & (present | Relies.LibraryHolds)) == 0) return read;
        if (DealsWithAbsence(node, 0) || read.Relies.HasFlag(Relies.KeyPresent) && OptionalAtEveryReturn(node))
        {
            read.Relies &= ~(present | Relies.LibraryHolds);
            read.Detail ??= OrAbsent;
            return read;
        }
        // spec: CMP-HIL-005(6,7). A proof can discharge the check, but the read still requires an item.
        if (Project is { } project && (read.Relies & present) != 0)
            RequiredRead(project, node, read.Relies, source);
        var (list, key) = (SkipParentheses(node.ExpressionSlot!), node.Kind == Kind.ElementAccessExpression ? SkipParentheses(node.ArgumentExpression()!) : null);
        if (read.Kind == OpKind.ReadAt && key is { Kind: Kind.PostfixUnaryExpression, OperatorKind: Kind.PlusPlusToken,
            ExpressionSlot: { Kind: Kind.Identifier } before } && asked.ContainsKey(key)) key = before;
        var text = SourceText(SkipParentheses(node));
        if (Before(node, (test, isTrue) => ShowsPresent(test, isTrue, text), isConstant: false) is { } found)
            Note(read, found, ["[]", Writes.Gone, Writes.Shorter], node);
        else if (read.Relies.HasFlag(Relies.InRange) && key is not null && IsInside(node, list, key) is { } inside)
        {
            Note(read, inside, [Writes.Shorter], node);
            // The length that the position is held against may have been read before.
            if (MeasuredBy(inside, key, SourceText(list)) is { } measured) Note(read, measured, [Writes.Shorter], node, ofList: true);
        }
        else if (read.Relies.HasFlag(Relies.KeyPresent) && key is not null && IsKeyOf(node, list, key) is { } own)
            Note(read, own, [Writes.Gone], node);
        return read;
    }

    // spec: CMP-HIL-005(2,6), INTRINSIC-013(4). A fixed view cannot append.
    // A discarded assignment result does not make the store optional.
    private void CheckViewIndex(Op write, Node target, Checking.Type type)
    {
        if (!ArmsOf(type).Exists(arm => arm.Symbol is { } symbol && IsLibrary(symbol) &&
            Enum.TryParse<ByteViewKind>(symbol.Name, out var kind) && kind.IsTypedArray())) return;

        write.Relies |= Relies.InRange;
        var list = SkipParentheses(target.ExpressionSlot!);
        var key = SkipParentheses(target.ArgumentExpression()!);
        // Two calls with the same text can return different views.
        if (list.Kind == Kind.CallExpression || IsInside(target, list, key) is not { } inside) return;
        Note(write, inside, [Writes.Shorter], target);
        if (MeasuredBy(inside, key, SourceText(list)) is { } measured)
            Note(write, measured, [Writes.Shorter], target, ofList: true);
    }

    private void Note(Op read, Node test, HashSet<string> members, Node node, bool ofList = false)
    {
        // spec: CMP-HIL-005(2,6). The test must refer to the same
        // bindings as the access. A same-named inner variable cannot
        // inherit the outer variable's range or presence proof.
        var sameBindings = true;
        var evidence = test.Kind == Kind.VariableDeclaration ? test.InitializerSlot : test;
        bool DifferentBinding(Node at, string name, Symbol symbol) =>
            at.Kind == Kind.Identifier && at.Text == name && at.Parent is { } parent && IsUse(at, parent) &&
                Named(at) is { } other && other != symbol ||
            at.Children.Any(child => DifferentBinding(child, name, symbol));

        HashSet<Variable> used = [];
        Path(node.ExpressionSlot!);
        var atIndex = past;
        if (node.Kind == Kind.ElementAccessExpression && !ofList)
        {
            var index = SkipParentheses(node.ArgumentExpression()!);
            if (read.Kind == OpKind.ReadAt && index is { Kind: Kind.PostfixUnaryExpression, OperatorKind: Kind.PlusPlusToken,
                ExpressionSlot: { Kind: Kind.Identifier } before } && asked.TryGetValue(index, out var saved))
            {
                // The increment itself cannot invalidate its old value.
                // Any earlier change to the same binding still can.
                atIndex = saved;
                index = before;
            }
            Path(index);
        }
        if (KeepsLength(SkipParentheses(node.ExpressionSlot!))) members.ExceptWith([Writes.Gone, Writes.Shorter]);
        shown.Add((read, atIndex, asked.GetValueOrDefault(test), members, used, sameBindings));

        void Path(Node at)
        {
            at = SkipParentheses(at);
            if (at.Kind == Kind.PropertyAccessExpression) members.Add(at.NameSlot!.Text);
            else if (at.Kind == Kind.ElementAccessExpression) members.Add("[]");
            if (at.Kind == Kind.Identifier && Named(at) is { } symbol)
            {
                if (evidence != null && evidence != node.ExpressionSlot && DifferentBinding(evidence, at.Text, symbol))
                    sameBindings = false;
                if (VariableOf(symbol) is { Changes: true } variable) used.Add(variable);
            }
            if (at.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.NonNullExpression) Path(at.ExpressionSlot!);
            if (at.Kind == Kind.ElementAccessExpression) Path(at.ArgumentExpression()!);
            if (at.Kind == Kind.BinaryExpression)
            {
                Path(at.LeftSlot!);
                Path(at.RightSlot!);
            }
        }
    }

    // Whether the program does with the value only what can be done with undefined as well.
    // spec: CMP-HIL-005(7). For an unexported generic lookup all
    // direct calls must admit undefined. An escape, an open argument or
    // a single required result keeps the check in the shared body.
    private bool OptionalAtEveryReturn(Node node)
    {
        if (SkipOuterParentheses(node).Parent is not { Kind: Kind.ReturnStatement,
                Parent: { Kind: Kind.Block, Parent: { Kind: Kind.FunctionDeclaration, Parent: SourceFile file,
                    TypeSlot: { } result, NameSlot: { } name } declaration } } ||
            (TypeAt(node).Flags & TypeFlags.TypeParameter) == 0 ||
            checker.GetTypeFromTypeNode(result) != TypeAt(node) ||
            HasSyntacticModifier(declaration, ModifierFlags.Export | ModifierFlags.Default) ||
            Named(name) is not { } symbol || Declarations(symbol).Count != 1 || changed.Contains(symbol) ||
            own.Count != 1) return false;
        var found = false;
        return Visit(file) && found;

        bool Visit(Node at)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (at.Kind == Kind.Identifier && at != name && at.Text == name.Text)
            {
                if (at.Parent is not { Kind: Kind.CallExpression } call || call.ExpressionSlot != at ||
                    Named(at) != symbol || (TypeAt(call).Flags & TypeFlags.Union) == 0 ||
                    !TypeAt(call).Types().Any(t => (t.Flags & TypeFlags.Undefined) != 0)) return false;
                found = true;
            }
            return at.Children.All(Visit);
        }
    }

    // spec: CMP-HIL-005(1,7,10). Only an inline predicate with no declared
    // result can let its caller consume the lookup by truthiness alone.
    private bool PredicateRead(Node arrow) =>
        arrow is { Kind: Kind.ArrowFunction, TypeSlot: null, BodySlot.Kind: not Kind.Block } &&
        !HasSyntacticModifier(arrow, ModifierFlags.Async) && IsArrayPredicate(arrow);

    // spec: CMP-HIL-005(1,4). The same test can consume a direct
    // lookup or the value selected by a fallback.
    private static bool TestsTruth(Node parent, Node operand) => parent.Kind switch
    {
        Kind.PrefixUnaryExpression => parent.OperatorKind == Kind.ExclamationToken,
        Kind.IfStatement or Kind.WhileStatement or Kind.DoStatement => parent.ExpressionSlot == operand,
        Kind.ForStatement or Kind.ConditionalExpression => parent.ConditionSlot == operand,
        _ => false,
    };

    // What is missing is undefined, or the null that a default put in its place.
    private bool DealsWithAbsence(Node value, int depth, Kinds missing = Kinds.Undefined)
    {
        if (depth > 8) return false;
        var node = value;
        while (node.Parent is { Kind: Kind.ParenthesizedExpression } outer) node = outer;
        var parent = node.Parent!;
        if (TestsTruth(parent, node)) return true;
        switch (parent.Kind)
        {
            case Kind.ExpressionStatement or Kind.TypeOfExpression or Kind.VoidExpression: return true;
            case Kind.ConditionalExpression: return DealsWithAbsence(parent, depth + 1, missing);
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.CallExpression when parent.ExpressionSlot == node:
                return parent.QuestionDotTokenSlot is not null && ChainDeals(parent, depth);
            case Kind.BinaryExpression:
                var isLeft = parent.LeftSlot == node;
                return parent.OperatorTokenSlot!.Kind switch
                {
                    Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken or Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken => true,
                    Kind.QuestionQuestionToken or Kind.BarBarToken => isLeft ? TakesDefault(parent) : DealsWithAbsence(parent, depth + 1, missing),
                    Kind.QuestionQuestionEqualsToken or Kind.BarBarEqualsToken => isLeft,
                    // `a && b` is a where a is not there.
                    Kind.AmpersandAmpersandToken => DealsWithAbsence(parent, depth + 1, missing),
                    Kind.AmpersandAmpersandEqualsToken => isLeft && DealsWithAbsence(parent, depth + 1, missing),
                    _ => false,
                };
            // spec: TS-COLLECTION-001(32)
            case Kind.Parameter:
                return parent.InitializerSlot == node && parent.TypeSlot is { } type &&
                    T(TypeAt(type)) is { IsOpen: false } parameter && parameter.May(missing);
            case Kind.VariableDeclaration:
                if (parent.InitializerSlot == node && parent.TypeSlot is not null && parent.NameSlot is { Kind: Kind.Identifier } binding &&
                    T(TypeAt(binding)) is { IsOpen: false } declared && declared.May(missing)) return true;
                if (parent.InitializerSlot == node && parent.Symbol() is { } holder && HoldsMissing(Declared(holder)) == missing) return true;
                return parent.InitializerSlot == node && parent.NameSlot is { Kind: Kind.Identifier } name && parent.Symbol() is { } own && Declared(own) is { } symbol && !changed.Contains(symbol) && UsesOf(symbol, parent, name.Text) is { } uses &&
                    uses.TrueForAll(use => DealsWithAbsence(use, depth + 1, missing) || Before(use, (test, isTrue) => ShowsPresent(test, isTrue, name.Text, missing), isConstant: true) is not null);
            // The place says that there may be nothing.
            case Kind.ArrowFunction when parent.BodySlot == node && PredicateRead(parent): return true;
            case Kind.CallExpression or Kind.NewExpression or Kind.ReturnStatement or Kind.PropertyAssignment or Kind.ArrowFunction or Kind.ArrayLiteralExpression or Kind.YieldExpression:
                return checker.GetContextualTypeOf(node) is { } place && T(place) is { IsOpen: false } wanted && wanted.May(missing);
            default: return false;
        }
    }

    private readonly Dictionary<Symbol, Kinds> holdsMissing = [];

    // Whether an inferred variable has room for the missing item of the
    // lookup that it starts with. Every use then tests it, follows a test
    // or a default, or only shows it. Nothing written later is missing, so
    // what a test has shown stays so, also in a function made after it.
    // `let first = names[0] ?? null` has room for that null in the same way.
    // spec: CMP-HIL-005(4,7,9)
    private Kinds HoldsMissing(Symbol symbol)
    {
        if (holdsMissing.TryGetValue(symbol, out var known)) return known;
        holdsMissing[symbol] = Kinds.None;
        return holdsMissing[symbol] = Holds();

        Kinds Holds()
        {
            if (symbol.ValueDeclaration is not { Kind: Kind.VariableDeclaration, TypeSlot: null, NameSlot: { Kind: Kind.Identifier } name, InitializerSlot: { } initial } declaration ||
                !own.Contains(GetSourceFileOfNode(declaration)!) || (GetCombinedNodeFlags(declaration) & NodeFlags.BlockScoped) == 0) return Kinds.None;
            var first = SkipParentheses(initial);
            // A closure can invalidate a refinement before an inferred copy.
            // Preserve the absent arm across copies, including captured locals.
            // Read() still checks each use that needs the narrower type.
            if (first.Kind == Kind.Identifier && captured.Contains(symbol) && Project?.Level4 != true &&
                T(TypeAt(first)) is { IsOpen: false } seen && seen.Only(Kinds.Primitive) && !seen.May(Kinds.Absent))
            {
                var read = first;
                HashSet<Symbol> visited = [];
                while (Named(read) is { } source && visited.Add(source))
                {
                    if (writtenByCapture.Contains(source))
                    {
                        var domain = T(TypeOf(source));
                        if (domain.Only(seen.Kinds | Kinds.Absent) && (domain.Kinds & Kinds.Absent) is Kinds.Null or Kinds.Undefined)
                            return domain.Kinds & Kinds.Absent;
                        break;
                    }
                    if (changed.Contains(source) || source.ValueDeclaration is not { Kind: Kind.VariableDeclaration,
                        TypeSlot: null, InitializerSlot: { Kind: Kind.Identifier } previous }) break;
                    read = previous;
                }
            }
            if (Missing(first) is not { } missing ||
                T(TypeAt(initial)) is not { IsOpen: false } item || item.May(missing) ||
                UsesOf(symbol, declaration, name.Text) is not { } uses) return Kinds.None;
            var isPlain = !changed.Contains(symbol) && !captured.Contains(symbol);
            // A constant that is only tested keeps the value in its own storage.
            if (isPlain && missing == Kinds.Undefined && uses.TrueForAll(use => DealsWithAbsence(use, 1, missing) || Shown(use))) return Kinds.None;
            return uses.TrueForAll(use => IsReplaced(use) || DealsWithAbsence(use, 1, missing) || Shown(use) || OnlyShows(use, isPlain) || isPlain && IsPlacedDefault(use, initial)) ? missing : Kinds.None;

            bool Shown(Node use) => Before(use, (test, isTrue) => ShowsPresent(test, isTrue, name.Text, missing), isConstant: true, declaration) is not null;

            Kinds? Missing(Node first) => first switch
            {
                { Kind: Kind.ElementAccessExpression, QuestionDotTokenSlot: null } => Kinds.Undefined,
                { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken } when IsLookup(first.LeftSlot!) &&
                    T(TypeAt(first.RightSlot!)).Kinds is var other && other is Kinds.Undefined or Kinds.Null => other,
                _ => null,
            };
        }
    }

    private static TypeRef OrMissing(TypeRef type, Kinds missing) => new(type.Text + (missing == Kinds.Null ? " | null" : " | undefined"), type.Kinds | missing)
    {
        Shape = new(() => Caldril.Shapes.Ty.Or(type.Shape!.Value, missing == Kinds.Null ? Caldril.Shapes.Ty.Null : Caldril.Shapes.Ty.Undefined)),
    };

    private static bool IsReplaced(Node use) => SkipOuterParentheses(use) is var target &&
        target.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } set && set.LeftSlot == target;

    // spec: CMP-HIL-005(9). A place that takes anything. After a test
    // found nothing there, the type of the variable is never.
    private bool OnlyShows(Node use, bool isPlain)
    {
        if (!isPlain && (TypeAt(use).Flags & TypeFlags.Never) == 0) return false;
        var node = SkipOuterParentheses(use);
        return node.Parent!.Kind == Kind.TemplateSpan || node.Parent.Kind == Kind.CallExpression && node.Parent.ExpressionSlot != node &&
            checker.GetContextualTypeOf(node) is { } place && T(place).IsOpen;
    }

    // What the default of a lookup adds, where TypeScript takes the
    // item for present and leaves the default out of the type.
    private TypeRef WithDefault(Node expression, TypeRef type, bool observed = false)
    {
        var alternative = T(TypeAt(expression.RightSlot!));
        return alternative.Only(Kinds.Primitive) && !type.IsOpen && (alternative.Kinds & ~type.Kinds) != 0 &&
            IsLookup(expression.LeftSlot!) && (observed || HoldsDefault(expression))
            ? new(type.Text + " | " + alternative.Text, type.Kinds | alternative.Kinds)
              { Shape = new(() => Caldril.Shapes.Ty.Or(type.Shape!.Value, alternative.Shape!.Value)) } : type;
    }

    private bool IsLookup(Node read)
    {
        read = WithoutClaims(read);
        while (IsOptionalChain(read) && read.ExpressionSlot is { } inner) read = WithoutClaims(inner);
        // `r.x` on a dictionary is the same lookup as `r["x"]`: no member is declared under the name.
        return read.Kind == Kind.ElementAccessExpression ||
            read is { Kind: Kind.PropertyAccessExpression, NameSlot.Kind: Kind.Identifier } && SymbolOf(read) is null &&
            (TypeAt(read.ExpressionSlot!).Flags & TypeFlags.Any) == 0;
    }

    // spec: CMP-HIL-005(1,11). A member that nobody declared takes the
    // value as it is. At level 4 a later read of it could not be proved,
    // so there the literal has to go where its members are not typed.
    private bool HoldsDefault(Node expression)
    {
        var node = SkipOuterParentheses(expression);
        if (node.Parent is { Kind: Kind.VariableDeclaration, TypeSlot: null } variable && variable.InitializerSlot == node &&
            variable.Symbol() is { } holder && HoldsMissing(Declared(holder)) is not Kinds.None and var held)
            return T(TypeAt(expression.RightSlot!)).Kinds == held;
        // A variable with that room takes the same default again.
        if (node.Parent is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken } set && set.RightSlot == node &&
            SkipParentheses(set.LeftSlot!) is { Kind: Kind.Identifier } target && Named(target) is { } again && HoldsMissing(Declared(again)) is not Kinds.None and var room)
            return T(TypeAt(expression.RightSlot!)).Kinds == room;
        // A place declared to take anything takes the default as well: `console.log(rows[1] ?? "none")`.
        if (node.Parent is { Kind: Kind.CallExpression or Kind.NewExpression or Kind.ReturnStatement or Kind.ArrowFunction or Kind.VariableDeclaration } taker &&
            (taker.Kind == Kind.ReturnStatement || taker.ExpressionSlot != node) &&
            checker.GetContextualTypeOf(node) is { } anything && (anything.Flags & (TypeFlags.Any | TypeFlags.Unknown)) != 0)
            return true;
        return node.Parent is { Kind: Kind.PropertyAssignment } && MemberTakes(node, TypeAt(expression.RightSlot!));
    }

    // `const n = names[0] ?? null` put in a literal, as `{ n }` or `{ first: n }`,
    // is the same member as with the default written there.
    // spec: CMP-HIL-005(1,11)
    private bool IsPlacedDefault(Node use, Node initial)
    {
        var node = SkipOuterParentheses(use);
        return node.Parent is { Kind: Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment } &&
            SkipParentheses(initial) is { Kind: Kind.BinaryExpression } choice && MemberTakes(node, TypeAt(choice.RightSlot!));
    }

    // Whether the place of a member of a literal has room for what a default puts there.
    private bool MemberTakes(Node node, Checking.Type alternative)
    {
        var literal = node.Parent!;
        while (literal.Parent is { Kind: Kind.PropertyAssignment or Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression or Kind.ParenthesizedExpression } outer) literal = outer;
        // The destination can also say itself that the member takes the default.
        if (checker.GetContextualTypeOf(node) is { } member && !T(member).IsOpen &&
            checker.IsTypeAssignableTo(alternative, member)) return true;
        if (Project?.Level4 == true) return checker.GetContextualTypeOf(literal) is { } taken && T(taken).IsOpen;
        return checker.GetContextualTypeOf(node) is not { } place || T(place).IsOpen || InfersResult(literal);
    }

    // The callback of a generic call, whose own result is what gives the type that the result is then expected to have.
    private bool InfersResult(Node result)
    {
        var callback = result.Parent is { Kind: Kind.ReturnStatement } ? Holder(result) : result.Parent;
        return callback is { Kind: Kind.ArrowFunction, TypeSlot: null, Parent: { Kind: Kind.CallExpression, TypeArgumentsList: null or { Count: 0 } } call } &&
            call.ExpressionSlot != callback &&
            checker.GetResolvedSignature(call, CheckMode.Normal)?.Declaration?.TypeParametersList is { Count: > 0 };
    }

    // A variable declared with room for that default is narrowed by its
    // own initializer to the type without it. A member that takes the
    // variable as it is still gets what the variable holds.
    private Operand MemberValue(Node node)
    {
        if (SkipParentheses(node) is { Kind: Kind.Identifier } name && Named(name) is { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } } symbol &&
            SkipParentheses(initial) is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken } choice &&
            IsLookup(choice.LeftSlot!) && T(TypeAt(choice.RightSlot!)) is var alternative && alternative.Only(Kinds.Primitive) && (alternative.Kinds & ~T(TypeAt(choice)).Kinds) != 0 &&
            VariableOf(symbol) is { } variable && !InWith(name) && Unassigned(variable, name) == Relies.None &&
            (alternative.Kinds & ~variable.Type.Kinds) == 0 && !variable.Type.IsOpen)
            return ValueOf(variable, name);
        return Value(node);
    }

    // spec: TS-COLLECTION-001(32,43,44). A default can be
    // wider than the inferred result when the checker believes
    // the read is always present. Check its actual destination.
    private bool TakesDefault(Node expression)
    {
        var alternative = TypeAt(expression.RightSlot!);
        if (checker.IsTypeAssignableTo(alternative, TypeAt(expression))) return true;
        if (T(alternative).Only(Kinds.Primitive) && HoldsDefault(expression)) return true;
        // spec: TS-COLLECTION-001(44), TS-OBJECT-019(2). A literal
        // beside a tested read can lack fields. Only a later use of
        // a required field depends on its presence.
        if (SkipParentheses(expression.RightSlot!).Kind == Kind.ObjectLiteralExpression &&
            T(TypeAt(expression)).Shape?.Value.Arms.ToArray() is
                [Caldril.Shapes.View { ClassName: null, Tail.Kind: Caldril.Shapes.TailKind.Exact or Caldril.Shapes.TailKind.Open }])
            return true;
        var node = SkipOuterParentheses(expression);
        while (node.Parent is { } parent)
        {
            if (TestsTruth(parent, node) && checker.IsTypeAssignableTo(checker.GetNonNullableType(alternative), TypeAt(expression)))
                return true;
            if (checker.GetContextualTypeOf(node) is { } place && checker.IsTypeAssignableTo(alternative, place))
                return true;
            switch (parent.Kind)
            {
                // spec: CMP-HIL-005(1,4). A later fallback removes the
                // absent alternatives before its result reaches the destination.
                case Kind.BinaryExpression when parent.LeftSlot == node &&
                    parent.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken &&
                    checker.IsTypeAssignableTo(checker.GetNonNullableType(alternative), TypeAt(expression)):
                    return true;
                case Kind.VariableDeclaration when parent.InitializerSlot == node &&
                    T(alternative).Only(Kinds.Absent):
                    return ObservesCopy(parent, alternative);
                case Kind.AsExpression or Kind.TypeAssertionExpression:
                    return checker.IsTypeAssignableTo(alternative, TypeAt(parent));
                case Kind.TemplateSpan or Kind.TypeOfExpression or Kind.VoidExpression: return true;
                // spec: TS-REGEXP-004(5). Comparing the default
                // is itself a test, even if the declared type omits it.
                case Kind.BinaryExpression when parent.OperatorTokenSlot!.Kind is Kind.EqualsEqualsEqualsToken or
                    Kind.ExclamationEqualsEqualsToken or Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken: return true;
                case Kind.BinaryExpression when parent.OperatorTokenSlot!.Kind == Kind.PlusToken:
                    return T(TypeAt(parent)).Only(Kinds.String);
                case Kind.ConditionalExpression when parent.ConditionSlot != node:
                case Kind.BinaryExpression when parent.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken:
                    node = SkipOuterParentheses(parent);
                    break;
                default: return false;
            }
        }
        return false;
    }

    // `a[0]?.b.c()` is undefined as a whole where there is no a[0], and its type may leave that out.
    private bool ChainDeals(Node link, int depth)
    {
        while (link.Parent is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.CallExpression or Kind.NonNullExpression } next && next.ExpressionSlot == link) link = next;
        // spec: TS-REGEXP-004(5). A short chain can give undefined
        // to a template or a display even when the index type omits it.
        var parent = SkipOuterParentheses(link).Parent;
        if (parent?.Kind == Kind.TemplateSpan ||
            parent is { Kind: Kind.CallExpression, ExpressionSlot: { } call } &&
            SymbolOf(call) is { Name: "log" or "info" or "debug" or "warn" or "error" } method && IsLibrary(method) &&
            call.ExpressionSlot is { } receiver && TypeAt(receiver).Symbol is { Name: "Console" }) return true;
        return !SaysItIsThere(TypeAt(link)) || DealsWithAbsence(link, depth + 1);
    }

    // Every use of a variable that is declared here and never given another value.
    private List<Node>? UsesOf(Symbol symbol, Node declaration, string name)
    {
        var scope = declaration.Parent?.Parent?.Parent;
        if (scope is null || declaration.Parent!.Parent!.Kind != Kind.VariableStatement) return null;
        // One that others can import is used where this does not look.
        if (declaration.Parent.Parent.ModifiersList?.Exists(static modifier => modifier.Kind == Kind.ExportKeyword) == true) return null;
        List<Node> uses = [];
        var todo = new Stack<Node>([scope]);
        while (todo.TryPop(out var node))
        {
            if (node.Kind == Kind.Identifier && node.Text == name && node.Parent is { } parent && (parent.Kind == Kind.ExportSpecifier || IsUse(node, parent)) && Named(node) == Declared(symbol))
                if (parent.Kind == Kind.ExportSpecifier) return null;
                else uses.Add(node);
            foreach (var child in node.Children) todo.Push(child);
        }
        return uses;
    }

    private readonly Dictionary<Symbol, bool> keepLength = [];

    // Whether a list can't lose an item, whatever else the program does: a constant holds the list that was made for it,
    // and every use of it reads, sets or adds items in place. No other code has the list, so a call or an await in between
    // matters as little as a `pop` of another list.
    // spec: CMP-HIL-005(2)
    private bool KeepsLength(Node list)
    {
        if (list.Kind != Kind.Identifier || Named(list) is not { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } made } declaration } symbol ||
            changed.Contains(symbol)) return false;
        if (!keepLength.TryGetValue(symbol, out var keeps))
            keepLength[symbol] = keeps = IsNewList(SkipParentheses(made)) && UsesOf(symbol, declaration, list.Text) is { } uses && uses.TrueForAll(StaysHere);
        return keeps;

        bool StaysHere(Node use)
        {
            var at = SkipOuterParentheses(use);
            var parent = at.Parent!;
            return parent.Kind switch
            {
                // The caller has it only once this function is done. A function made inside could still read it then.
                Kind.ReturnStatement => !captured.Contains(symbol),
                Kind.ForOfStatement => parent.ExpressionSlot == at,
                Kind.SpreadElement => true,
                Kind.ElementAccessExpression => parent.ExpressionSlot == at && TakesItem(parent),
                Kind.PropertyAccessExpression when SkipOuterParentheses(parent) is var member && member.Parent is { } outer => parent.NameSlot!.Text switch
                {
                    "length" => !IsAssignmentTarget(member),
                    "push" or "unshift" or "at" or "slice" or "concat" or "includes" or "indexOf" or "lastIndexOf" or "join" =>
                        outer.Kind == Kind.CallExpression && outer.ExpressionSlot == member && SymbolOf(parent) is { } method && IsLibrary(method),
                    _ => false,
                },
                _ => false,
            };
        }

        // `names[0]()` and a tagged template give the list to the function as `this`, and `delete` takes the item out.
        static bool TakesItem(Node item)
        {
            while (item.Parent is { Kind: Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.AsExpression or Kind.SatisfiesExpression or Kind.TypeAssertionExpression } outer) item = outer;
            return item.Parent is { } user && user.Kind is not (Kind.DeleteExpression or Kind.TaggedTemplateExpression) && !(user.Kind == Kind.CallExpression && user.ExpressionSlot == item);
        }

        bool IsNewList(Node from) => from.Kind == Kind.ArrayLiteralExpression ||
            from is { Kind: Kind.CallExpression, ExpressionSlot: { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "map" or "filter" or "slice" or "concat" or "split" or "toSorted" or "toReversed" } access } &&
                SymbolOf(access) is { } method && IsLibrary(method);
    }

    // The test around or before the place that shows something of it. What only a constant holds is still so in a
    // function that is made there.
    private static Node? Before(Node place, Func<Node, bool, bool> shows, bool isConstant, Node? variable = null)
    {
        for (var at = place; at.Parent is { } parent; at = parent)
        {
            var found = parent.Kind switch
            {
                Kind.IfStatement when at == parent.StatementSlot => Implied(parent.ExpressionSlot!, true, shows),
                Kind.IfStatement when at == parent.ElseStatementSlot => Implied(parent.ExpressionSlot!, false, shows),
                Kind.ConditionalExpression when at == parent.WhenTrueSlot => Implied(parent.ConditionSlot!, true, shows),
                Kind.ConditionalExpression when at == parent.WhenFalseSlot => Implied(parent.ConditionSlot!, false, shows),
                Kind.BinaryExpression when at == parent.RightSlot && parent.OperatorTokenSlot!.Kind is Kind.AmpersandAmpersandToken or Kind.BarBarToken => Implied(parent.LeftSlot!, parent.OperatorTokenSlot!.Kind == Kind.AmpersandAmpersandToken, shows),
                Kind.WhileStatement when at == parent.StatementSlot => Implied(parent.ExpressionSlot!, true, shows),
                Kind.ForStatement when (at == parent.StatementSlot || at == parent.IncrementorSlot) && parent.ConditionSlot is { } condition => Implied(condition, true, shows),
                Kind.Block or Kind.SourceFile or Kind.ModuleBlock or Kind.CaseClause or Kind.DefaultClause => Earlier(parent, at),
                _ => null,
            };
            if (found is not null) return found;
            // Outside its block the same name is another variable.
            if (variable is not null && parent == variable.Parent!.Parent!.Parent) return null;
            if (!isConstant && (IsFunctionLikeDeclaration(parent) || parent.Kind is Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration)) return null;
        }
        return null;

        // One that left where it was not so.
        Node? Earlier(Node block, Node at)
        {
            var statements = block.StatementsList ?? [];
            var first = variable is null ? -1 : statements.IndexOf(variable.Parent!.Parent!);
            foreach (var before in statements.Skip(first + 1))
            {
                if (before == at) break;
                if (variable != null && Fills(before, variable.NameSlot!.Text)) return before;
                if (before.Kind != Kind.IfStatement) continue;
                if ((Leaves(before.StatementSlot!) || variable != null && Fills(before.StatementSlot!, variable.NameSlot!.Text)) && Implied(before.ExpressionSlot!, false, shows) is { } no) return no;
                if (before.ElseStatementSlot is { } other && Leaves(other) && Implied(before.ExpressionSlot!, true, shows) is { } yes) return yes;
            }
            return null;
        }
    }

    // Whether a statement always leaves the variable with a value: `v = 0;` and `v ??= 0;`.
    private static bool Fills(Node statement, string variable) => statement.Kind switch
    {
        Kind.ExpressionStatement => SkipParentheses(statement.ExpressionSlot!) is
            { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.EqualsToken or Kind.QuestionQuestionEqualsToken } set && Is(set.LeftSlot!, variable),
        Kind.Block => statement.StatementsList is { } inner && inner.Exists(one => one.Kind == Kind.ExpressionStatement && Fills(one, variable)),
        _ => false,
    };

    private static bool Leaves(Node statement) => statement.Kind switch
    {
        Kind.ReturnStatement or Kind.ThrowStatement or Kind.BreakStatement or Kind.ContinueStatement => true,
        Kind.Block => statement.StatementsList is [.., var last] && Leaves(last),
        Kind.IfStatement => statement.ElseStatementSlot is { } other && Leaves(statement.StatementSlot!) && Leaves(other),
        _ => false,
    };

    // The part of a condition that shows it where the condition came out so, through `!`, `&&` and `||`.
    private static Node? Implied(Node condition, bool isTrue, Func<Node, bool, bool> shows)
    {
        condition = SkipParentheses(condition);
        if (condition is { Kind: Kind.PrefixUnaryExpression, OperatorKind: Kind.ExclamationToken }) return Implied(condition.ExpressionSlot!, !isTrue, shows);
        if (condition is not { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.AmpersandAmpersandToken or Kind.BarBarToken }) return shows(condition, isTrue) ? condition : null;
        // Both came out so, or it takes both: then it was so when the first one ran.
        var both = condition.OperatorTokenSlot!.Kind == Kind.AmpersandAmpersandToken == isTrue;
        var (left, right) = (Implied(condition.LeftSlot!, isTrue, shows), Implied(condition.RightSlot!, isTrue, shows));
        return both ? right ?? left : right is null ? null : left;
    }

    // Whether a test shows that what this text names is not undefined.
    private bool ShowsPresent(Node test, bool isTrue, string text, Kinds missing = Kinds.Undefined)
    {
        if (Is(test, text)) return isTrue;
        // `a?.b` is true only where a is there.
        if (isTrue && IsOptionalChain(test) && Is(Root(test), text)) return true;
        if (test.Kind == Kind.CallExpression)
            return isTrue && checker.GetResolvedSignature(test, CheckMode.Normal) is { } signature && checker.GetTypePredicateOfSignature(signature) is not null && test.ArgumentsList is { } given && given.Exists(one => Is(one, text));
        if (test.Kind != Kind.BinaryExpression) return false;
        var by = test.OperatorTokenSlot!.Kind;
        var (left, right) = (SkipParentheses(test.LeftSlot!), SkipParentheses(test.RightSlot!));
        if (by == Kind.InstanceOfKeyword) return isTrue && Is(left, text);
        if (by is not (Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken or Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken)) return false;
        var isSame = by is Kind.EqualsEqualsEqualsToken or Kind.EqualsEqualsToken == isTrue;
        if (left is { Kind: Kind.TypeOfExpression } typed && right is { Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral } kind) return Is(typed.ExpressionSlot!, text) &&
            (missing == Kinds.Null ? isSame && kind.Text is not ("object" or "undefined") : isSame != (kind.Text == "undefined"));
        var (asked, other) = Is(left, text) || IsOptionalChain(left) && Is(Root(left), text) ? (left, right) : Is(right, text) ? (right, left) : (null, null);
        if (asked is null) return false;
        var isLoose = by is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken;
        if (missing == Kinds.Null && !isLoose)
        {
            if (other!.Kind == Kind.NullKeyword) return !isSame;
            if (other is { Kind: Kind.Identifier, Text: "undefined" } || other.Kind == Kind.VoidExpression) return false;
        }
        if (other is { Kind: Kind.Identifier, Text: "undefined" } || other!.Kind == Kind.VoidExpression || other.Kind == Kind.NullKeyword && isLoose) return !isSame;
        // Equal to something that is there.
        return isSame && T(TypeAt(other)) is { IsOpen: false } type && !type.May(isLoose ? Kinds.Absent : missing);
    }

    private static bool Is(Node node, string text) => SourceText(SkipParentheses(node)) == text;

    private static Node Root(Node chain)
    {
        while (chain.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.CallExpression)
        {
            var next = SkipParentheses(chain.ExpressionSlot!);
            if (chain.QuestionDotTokenSlot is not null) return next;
            chain = next;
        }
        return chain;
    }

    // The test that shows the position to be one of the list: from 0 on, and before its length.
    private Node? IsInside(Node read, Node list, Node index)
    {
        var text = SourceText(list);
        if (index.Kind == Kind.NumericLiteral && int.TryParse(index.Text, out var constant))
        {
            if (LengthOf(list) > constant)
            {
                asked[list] = past;
                return list;
            }
            if (list.Kind == Kind.Identifier && Named(list) is { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } made } begun } own && !changed.Contains(own) && LengthOf(made) > constant && Holder(begun) == Holder(read)) return begun;
            return Before(read, (test, isTrue) => ShowsLonger(test, isTrue, text, constant), isConstant: false);
        }
        // The last one is there if any is.
        if (IsLast(index, text)) return Before(read, (test, isTrue) => ShowsLonger(test, isTrue, text, 0), isConstant: false);
        if (index.Kind != Kind.Identifier || Named(index) is not { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } from } declaration } symbol) return null;
        var start = SkipParentheses(from);
        // Up from a number that is not below 0, as long as it is less than the length.
        if (IsWhole(start) && !shrinks.Contains(symbol)) return Before(read, (test, isTrue) => IsLess(test, isTrue, symbol, list, read), isConstant: false);
        // Down from the last, as long as it is not below 0.
        return IsLast(start, text) && !grows.Contains(symbol) && Holder(declaration) == Holder(read) ? Before(read, (test, isTrue) => IsNotNegative(test, isTrue, index.Text), isConstant: false) : null;
    }

    // How many items a list has at least, by how it is made: `[a, b]`, and one for `text.split(",")`.
    private static int LengthOf(Node made) => SkipParentheses(made) switch
    {
        { Kind: Kind.ArrayLiteralExpression, ElementsList: { } items } => items.Count(static item => item.Kind != Kind.SpreadElement),
        { Kind: Kind.CallExpression, ExpressionSlot: { Kind: Kind.PropertyAccessExpression, NameSlot.Text: "split" }, ArgumentsList: [{ Kind: Kind.StringLiteral, Text.Length: > 0 }] } => 1,
        _ => 0,
    };

    // The variable that had the length of the list, or its last position, for its first value: the one in the test, or the
    // position itself.
    private Node? MeasuredBy(Node test, Node index, string list)
    {
        foreach (var name in test.Kind == Kind.BinaryExpression ? new[] { SkipParentheses(test.LeftSlot!), SkipParentheses(test.RightSlot!), index } : [index])
            if (name.Kind == Kind.Identifier && Named(name) is { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } from } declaration } && (Is(from, list + ".length") || IsLast(SkipParentheses(from), list))) return declaration;
        return null;
    }

    private static bool IsLast(Node index, string list) => index is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.MinusToken } && Is(index.LeftSlot!, list + ".length") && SkipParentheses(index.RightSlot!) is { Kind: Kind.NumericLiteral, Text: "1" };

    // i < list.length, or a constant that was given the length.
    private bool IsLess(Node test, bool isTrue, Symbol index, Node list, Node read)
    {
        if (test.Kind != Kind.BinaryExpression) return false;
        var by = test.OperatorTokenSlot!.Kind;
        if (by == (isTrue ? Kind.LessThanToken : Kind.GreaterThanEqualsToken))
            return IsBinding(test.LeftSlot!, index) && IsLength(test.RightSlot!, list, read);
        return by == (isTrue ? Kind.GreaterThanToken : Kind.LessThanEqualsToken) &&
            IsBinding(test.RightSlot!, index) && IsLength(test.LeftSlot!, list, read);
    }

    private bool IsLength(Node node, Node list, Node read)
    {
        node = SkipParentheses(node);
        if (node.Kind == Kind.Identifier &&
            Named(node) is { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } from } declaration } symbol &&
            Holder(declaration) == Holder(read) && !changed.Contains(symbol)) node = SkipParentheses(from);
        if (node.Kind != Kind.PropertyAccessExpression || !Is(node, SourceText(list) + ".length")) return false;
        // Equal text can refer to a shadowed binding or run a call twice.
        // Note tracks writes along the path between the test and the read.
        return SamePath(list, node.ExpressionSlot!);
    }

    private bool SamePath(Node read, Node tested)
    {
        read = SkipParentheses(read);
        tested = SkipParentheses(tested);
        if (read.Kind != tested.Kind) return false;
        return read.Kind switch
        {
            Kind.Identifier => Named(read) is { } symbol && Named(tested) == symbol,
            Kind.ThisKeyword or Kind.StringLiteral or Kind.NumericLiteral => true,
            Kind.PropertyAccessExpression => SymbolOf(read) is { } member && (member.Flags & SymbolFlags.Accessor) == 0 &&
                SamePath(read.ExpressionSlot!, tested.ExpressionSlot!),
            Kind.ElementAccessExpression => SamePath(read.ExpressionSlot!, tested.ExpressionSlot!) &&
                SamePath(read.ArgumentExpression()!, tested.ArgumentExpression()!),
            _ => false,
        };
    }

    private static bool IsNotNegative(Node test, bool isTrue, string index) => isTrue && test.Kind == Kind.BinaryExpression && Is(test.LeftSlot!, index) &&
        (test.OperatorTokenSlot!.Kind == Kind.GreaterThanEqualsToken && Is(test.RightSlot!, "0") || test.OperatorTokenSlot.Kind == Kind.GreaterThanToken && SourceText(SkipParentheses(test.RightSlot!)) is "0" or "-1");

    // Whether a test of the length shows that there are more than this many.
    private static bool ShowsLonger(Node test, bool isTrue, string list, int than)
    {
        if (Is(test, list + ".length")) return isTrue && than == 0;
        if (test.Kind != Kind.BinaryExpression) return false;
        var (left, right) = (SkipParentheses(test.LeftSlot!), SkipParentheses(test.RightSlot!));
        var by = test.OperatorTokenSlot!.Kind;
        if (Is(right, list + ".length"))
            (left, right, by) = (right, left, by switch { Kind.LessThanToken => Kind.GreaterThanToken, Kind.GreaterThanToken => Kind.LessThanToken, Kind.LessThanEqualsToken => Kind.GreaterThanEqualsToken, Kind.GreaterThanEqualsToken => Kind.LessThanEqualsToken, _ => by });
        if (!Is(left, list + ".length") || right.Kind != Kind.NumericLiteral || !int.TryParse(right.Text, out var number)) return false;
        return by switch
        {
            Kind.GreaterThanToken => isTrue && number >= than,
            Kind.GreaterThanEqualsToken => isTrue && number > than,
            Kind.LessThanToken => !isTrue && number > than,
            Kind.LessThanEqualsToken => !isTrue && number >= than,
            Kind.EqualsEqualsEqualsToken or Kind.EqualsEqualsToken => isTrue ? number > than : number == 0 && than == 0,
            Kind.ExclamationEqualsEqualsToken or Kind.ExclamationEqualsToken => isTrue ? number == 0 && than == 0 : number > than,
            _ => false,
        };
    }

    // What shows the key to be one that the object has: `k in m`, or that k comes out of the object itself.
    private Node? IsKeyOf(Node read, Node owner, Node key)
    {
        var (text, name) = (SourceText(owner), SourceText(key));
        if (Before(read, Has, isConstant: false) is { } test) return test;
        if (key.Kind != Kind.Identifier || Named(key) is not { ValueDeclaration: { Kind: Kind.VariableDeclaration, Parent.Parent: { Kind: Kind.ForOfStatement or Kind.ForInStatement } loop } } symbol || changed.Contains(symbol)) return null;
        var from = SkipParentheses(loop.ExpressionSlot!);
        return (loop.Kind == Kind.ForInStatement ? Is(from, text) : from.Kind == Kind.CallExpression && SourceText(SkipParentheses(from.ExpressionSlot!)) is "Object.keys" or "Object.getOwnPropertyNames" && from.ArgumentsList is [var given] && Is(given, text)) ? loop : null;

        bool Has(Node test, bool isTrue)
        {
            if (!isTrue) return false;
            if (test is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.InKeyword }) return Is(test.LeftSlot!, name) && Is(test.RightSlot!, text);
            if (test.Kind != Kind.CallExpression) return false;
            var called = SourceText(SkipParentheses(test.ExpressionSlot!));
            return called == "Object.hasOwn" && test.ArgumentsList is [var first, var second] && Is(first, text) && Is(second, name) || called == text + ".hasOwnProperty" && test.ArgumentsList is [var only] && Is(only, name);
        }
    }

    // Takes back what a read relies on where nothing since the test can have undone it.
    // spec: CMP-HIL-005(2)
    private void SettleReads(Writes writes)
    {
        var undone = shown.Where(one => !one.SameBindings || one.At.Since(one.Test).Any(
            between => writes.Can(between, one.Members, one.Variables))).Select(static one => one.Op).ToHashSet();
        foreach (var (op, _, _, _, _, _) in shown)
            if (!undone.Contains(op)) op.Relies &= ~(Relies.InRange | Relies.KeyPresent);
    }
}
