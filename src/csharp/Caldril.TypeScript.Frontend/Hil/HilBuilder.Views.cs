using Caldril.Hil;
using Ownership = Caldril.Shapes.Ownership;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // A view inside a signature has no run-time operation of its own.
    internal List<Op> ImplicitViews { get; } = [];
}

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-006(14). Freshness permits new storage, but cannot
    // change the class that constructed the value.
    private void CheckClassView(Node site, Type from, Type to, bool result = false)
    {
        if (Project is not { IsRuntimeLibrary: false } project || from == to ||
            !ArmsOf(to).Exists(IsClass) || !shapes.StandsIn(from, to)) return;
        var detail = result ? shapes.Doubt(from, to, Ownership.Shared, static () => false)?.Reason : null;
        project.ImplicitViews.Add(new(OpKind.View) { From = T(from), Name = T(to).Text, Detail = detail == null ? HilShapes.IsStandIn : shapes.ExplainView(from, to, detail),
            Relies = Relies.ViewHolds, At = At(site) });

        static bool IsClass(Type type) => type.Symbol is { } symbol && (symbol.Flags & SymbolFlags.Class) != 0;
    }

    // spec: CMP-HIL-006(16). Only a fresh result can acquire the
    // destination's absent slot. A callback returning an alias is shared.
    private bool FreshRecordResult(Node expression, Type from, Type to)
    {
        if (expression.Kind != Kind.CallExpression) return false;
        // Contextual inference for then can include the destination itself
        // alongside the literal returned by the fulfillment callback.
        if ((from.Flags & TypeFlags.Union) != 0 && from.Types().Where(t => t != to).ToArray() is [var other])
            from = other;
        if (from.Symbol?.Declarations is not [{ Kind: Kind.ObjectLiteralExpression }] ||
            checker.GetPropertiesOf(to).Where(m => checker.GetPropertyOfType(from, m.Name) == null).ToArray() is not [var field] ||
            (field.Flags & SymbolFlags.Optional) == 0 || checker.IsReadonlySymbol(field) ||
            shapes.Doubt(from, to, Ownership.Outer, static () => false) != null ||
            checker.GetResolvedSignature(expression, CheckMode.Normal)?.Declaration is not { } producer) return false;
        if (LibraryDeclaration(producer))
            return expression.ArgumentsList is [var input] && (producer.Parent?.NameSlot?.Text, producer.NameSlot?.Text) switch
            {
                ("PromiseConstructor", "resolve") => SkipParentheses(input).Kind == Kind.ObjectLiteralExpression,
                ("Promise", "then") => Returned(input, 0) == Ownership.Whole,
                _ => false,
            };
        return Returned(producer, 0) == Ownership.Whole;
    }

    // A spread copies the list and not what is in it: `const rows: Loose[] = [...named]` gives each object a second name.
    // Only a write that breaks a member of the first type is refused. What could be written and is not stays in.
    // spec: CMP-HIL-006(12)
    private void CheckSpread(Node spread, Type? place)
    {
        var list = spread.ExpressionSlot!;
        if (Project is not { IsRuntimeLibrary: false } project || place is null ||
            checker.GetIterationTypesOfIterable(TypeAt(list), IterationUse.Spread, null).YieldType is not { } item || item == place ||
            (item.Flags & (TypeFlags.Primitive | TypeFlags.AnyOrUnknown | TypeFlags.Never)) != 0 || !checker.IsTypeAssignableTo(item, place) ||
            Owned(list) == Ownership.Whole) return;
        foreach (var arm in ArmsOf(item))
        {
            // A member that this arm does not declare is not one that its own code reads.
            if (shapes.SharedView(arm, place, false) is not (HilShapes.IsWrittenSo, var path) ||
                path?.Split('.', '[')[0] is { Length: > 0 } member && checker.GetPropertyOfType(arm, member) == null) continue;
            project.ImplicitViews.Add(new(OpKind.View) { From = T(arm), Name = T(place).Text, Detail = HilShapes.IsWrittenSo, Path = path, Relies = Relies.ViewHolds, At = At(spread) });
            return;
        }
    }

    // spec: CMP-HIL-006(12). A shared value keeps its writable type across a call.
    // Results flow out of the function. Arguments flow into it, even when the
    // library only reads the function itself. Use the ordinary view bans at each end.
    private void CheckViews(Node site, Type place, bool checkValue = false, bool read = false, Node? choice = null)
    {
        if (Project is not { IsRuntimeLibrary: false } project) return;
        var expression = SkipParentheses(site);
        if (expression.Kind == Kind.ConditionalExpression)
        {
            // A conditional can also create a fresh literal in the destination type.
            foreach (var branch in new[] { expression.WhenTrueSlot!, expression.WhenFalseSlot! })
                CheckViews(branch, place, Owned(branch) == Ownership.Shared, read || IsOnlyRead(site), choice ?? site);
            return;
        }
        if (expression is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or
            Kind.BarBarToken or Kind.AmpersandAmpersandToken })
        {
            // Only the right side of && can supply an object.
            if (expression.OperatorTokenSlot.Kind != Kind.AmpersandAmpersandToken)
                CheckViews(expression.LeftSlot!, place, Owned(expression.LeftSlot!) == Ownership.Shared, read || IsOnlyRead(site), choice ?? site);
            CheckViews(expression.RightSlot!, place, Owned(expression.RightSlot!) == Ownership.Shared, read || IsOnlyRead(site), choice ?? site);
            return;
        }
        var source = FreshArrow(expression) ?? (FreshInstance(expression) is { } instance
            ? checker.GetReturnTypeOfSignature(instance) : TypeAt(expression));
        if (checkValue && Checker.IsTupleType(source) && Checker.IsTupleType(place) && IsLoosened(source, place, site))
            project.ImplicitViews.Add(new(OpKind.View) { From = T(source), Name = T(place).Text,
                Detail = HilShapes.IsWrittenSo, Relies = Relies.ViewHolds, At = At(site) });
        // spec: CMP-HIL-006(12,13). An annotation or the join at
        // return can hide a tuple. Examine each result that can escape
        // through this call, including the body of a fixed callback.
        if (SkipOuter(choice ?? site).Parent is { Kind: Kind.CallExpression } callSite &&
            checker.GetSignaturesOfType(place, SignatureKind.Call) is [var expected] &&
            checker.GetAwaitedType(checker.GetReturnTypeOfSignature(expected)) is { } target &&
            checker.IsArrayType(target) && checker.GetAwaitedType(TypeAt(callSite)) == target)
        {
            var implementation = expression;
            while (implementation.Kind == Kind.Identifier && Named(implementation) is
                { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } } local &&
                initial.Pos < implementation.Pos && checker.IsFixedReceiver(local))
                implementation = SkipParentheses(initial);
            if (checker.GetSignaturesOfType(TypeAt(implementation), SignatureKind.Call) is
                [{ Declaration: { BodySlot: { } body, AsteriskTokenSlot: null } fn }] &&
                own.Contains(GetSourceFileOfNode(fn)!) && ReturnedValues(body).Exists(BorrowedTuple)) return;

            bool BorrowedTuple(Node value)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
                var result = SkipParentheses(value);
                if (result.Kind == Kind.ConditionalExpression)
                    return BorrowedTuple(result.WhenTrueSlot!) || BorrowedTuple(result.WhenFalseSlot!);
                if (result is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.QuestionQuestionToken or
                    Kind.BarBarToken or Kind.AmpersandAmpersandToken })
                    return result.OperatorTokenSlot.Kind != Kind.AmpersandAmpersandToken && BorrowedTuple(result.LeftSlot!) ||
                        BorrowedTuple(result.RightSlot!);
                return checker.GetAwaitedType(TypeAt(result)) is { } type && Checker.IsTupleType(type) &&
                    Owned(result) == Ownership.Shared && CheckTupleResult(type, target, checker.WritesFoldedTuple(fn, expected, target));
            }
        }
        if (source == place || (source.Flags & (TypeFlags.Primitive | TypeFlags.AnyOrUnknown | TypeFlags.Never)) != 0) return;
        // spec: CMP-HIL-006(12). Even an exported let is readonly through its module object.
        if (source.Symbol is { Declarations: [SourceFile] } && !read &&
            checker.GetPropertiesOf(place).Any(m => !checker.IsReadonlySymbol(m) && checker.GetPropertyOfType(source, m.Name) != null) &&
            !IsOnlyRead(site))
            project.ImplicitViews.Add(new(OpKind.View) { From = T(source), Name = T(place).Text,
                Detail = HilShapes.ReadonlySource, Relies = Relies.ViewHolds, At = At(site) });
        HashSet<(Type, Type, bool, bool)> seen = [];
        // spec: CMP-HIL-006(16). A fresh class in one arm is still an open source.
        Follow(source, place, checkValue || project.Level4 && choice != null &&
            source.Symbol is { } symbol && (symbol.Flags & SymbolFlags.Class) != 0, read);

        void Follow(Type from, Type to, bool check, bool onlyRead)
        {
            if (from == to || seen.Count >= 128 || !seen.Add((from, to, check, onlyRead))) return;
            if (((from.Flags | to.Flags) & (TypeFlags.Union | TypeFlags.Instantiable)) != 0)
            {
                var places = ArmsOf(to);
                foreach (var arm in ArmsOf(from))
                    if (!places.Contains(arm))
                        foreach (var target in places)
                            if (checker.IsTypeAssignableTo(arm, target)) Follow(arm, target, check, onlyRead);
                return;
            }
            if ((from.Flags & TypeFlags.Object) == 0 || (to.Flags & TypeFlags.Object) == 0) return;
            if (IsPromise(from) && IsPromise(to))
            {
                var supplied = checker.GetTypeArguments(from)[0];
                var expectedItem = checker.GetTypeArguments(to)[0];
                if (from != source || !FreshRecordResult(expression, supplied, expectedItem))
                    Follow(supplied, expectedItem, true, false);
                return;
            }
            // spec: CMP-HIL-006(12). Iterator results share their objects
            // with the producer. The argument of next travels the other way.
            if (to.Symbol is { Name: "Generator" or "AsyncGenerator" or "Iterator" or "AsyncIterator"
                or "IterableIterator" or "AsyncIterableIterator" } protocol && IsLibrary(protocol))
            {
                var asynchronous = protocol.Name.StartsWith("Async", StringComparison.Ordinal);
                var actual = checker.GetIterationTypesOfGeneratorFunctionReturnType(from, asynchronous);
                var wanted = checker.GetIterationTypesOfGeneratorFunctionReturnType(to, asynchronous);
                if (actual.YieldType is { } item && wanted.YieldType is { } shownItem)
                    Follow(item, shownItem, true, false);
                if (actual.ReturnType is { } result && wanted.ReturnType is { } shownResult)
                    Follow(result, shownResult, true, false);
                if (wanted.NextType is { } argument && actual.NextType is { } parameter)
                    Follow(argument, parameter, true, false);
                return;
            }
            // spec: CMP-HIL-006(12,14). Constructor arguments flow
            // inward like call arguments. The instance returned still
            // has to come from the class promised by the constructor.
            var kind = checker.GetSignaturesOfType(from, SignatureKind.Construct).Count != 0 &&
                checker.GetSignaturesOfType(to, SignatureKind.Construct).Count != 0 ? SignatureKind.Construct : SignatureKind.Call;
            if (checker.GetSignaturesOfType(from, kind) is [var takes] &&
                checker.GetSignaturesOfType(to, kind) is [var gives])
            {
                for (var i = 0; i < Math.Min(takes.Parameters.Count, gives.Parameters.Count); i++)
                {
                    var given = checker.GetTypeAtPosition(gives, i);
                    var accepted = checker.GetTypeAtPosition(takes, i);
                    if (given != accepted && checker.IsTypeAssignableTo(given, accepted))
                    {
                        CheckClassView(expression, given, accepted);
                        Follow(given, accepted, true, kind == SignatureKind.Call && ReadsParameter(takes, i));
                    }
                }
                if (from == source && expression.Kind == Kind.ArrowFunction && HasSyntacticModifier(expression, ModifierFlags.Async) &&
                    checker.GetAwaitedType(checker.GetReturnTypeOfSignature(takes)) is { } actual &&
                    checker.GetAwaitedType(checker.GetReturnTypeOfSignature(gives)) is { } expected)
                    CheckClassView(expression, actual, expected);
                else if (from == source)
                    CheckClassView(expression, checker.GetReturnTypeOfSignature(takes), checker.GetReturnTypeOfSignature(gives), result: true);
                // A contextually typed literal returned by an inline function
                // is made for this destination. An existing reference is shared.
                if (from != source || expression.Kind is not (Kind.ArrowFunction or Kind.FunctionExpression) ||
                    Returned(expression, 0) != Ownership.Whole)
                    Follow(checker.GetReturnTypeOfSignature(takes), checker.GetReturnTypeOfSignature(gives), true, false);
                return;
            }
            // spec: CMP-HIL-006(12,13). The callback can lend its tuple
            // to the result of the call. A read of that result cannot grow it.
            if (check && !onlyRead && Checker.IsTupleType(from) && CheckTupleResult(from, to)) return;
            if (check && checker.IsTypeAssignableTo(from, to) &&
                shapes.SharedView(from, to, onlyRead) is var (reason, path))
            {
                // Awaiting a local promise only to read the result need not expose
                // a writable view. A known incompatible store still takes priority.
                if (reason == HilShapes.CanWrite && IsPromise(source) && IsOnlyRead(site)) return;
                project.ImplicitViews.Add(new(OpKind.View) { From = T(from), Name = T(to).Text, Detail = reason,
                    // Diagnose the destination once, even if the joined type
                    // also exposes the same incompatible view.
                    Path = path, Relies = Relies.ViewHolds, At = At(choice ?? site) });
                return;
            }
            if (checker.IsArrayType(from) && checker.IsArrayType(to))
                Follow(checker.GetTypeArguments(from)[0], checker.GetTypeArguments(to)[0], check, false);
            else if (shapes.EntryOf(from) is { } held && shapes.EntryOf(to) is { } shown)
                Follow(held, shown, true, false);
        }

        bool CheckTupleResult(Type from, Type to, bool callbackWrites = false)
        {
            if (!checker.IsArrayType(to) || checker.IsReadonlyArrayType(to) || !checker.IsTypeAssignableTo(from, to) ||
                SkipOuter(choice ?? site).Parent is not { Kind: Kind.CallExpression } call ||
                checker.GetAwaitedType(TypeAt(call)) != to || !callbackWrites && IsOnlyRead(call)) return false;
            project.ImplicitViews.Add(new(OpKind.View) { From = T(from), Name = T(to).Text,
                Detail = HilShapes.IsWrittenSo, Relies = Relies.ViewHolds, At = At(site) });
            return true;
        }

        bool IsPromise(Type type) => type is TypeReference { TargetType: not null } &&
            type.Symbol is { Name: "Promise" or "PromiseLike" } symbol && IsLibrary(symbol);
    }

    // spec: CMP-HIL-006(12), TS-RECORD-001. A readonly dictionary can hold
    // mutable items. A dynamic key can expose a named item at the wider
    // index type, even when the expression is first saved in a variable.
    private void CheckDictionaryView(Node read, Type shown)
    {
        if (Project is not { IsRuntimeLibrary: false } project || (shown.Flags & TypeFlags.Object) == 0) return;
        var owner = checker.GetNonNullableType(TypeAt(read.ExpressionSlot!));
        if (checker.GetDictionaryIndex(owner) == null || checker.GetPropertiesOf(owner).Count == 0 || IsOnlyRead(read)) return;
        var key = TypeAt(read.ArgumentExpression()!);
        foreach (var member in checker.GetPropertiesOf(owner))
        {
            if (!checker.IsTypeAssignableTo(checker.GetStringLiteralType(member.Name), key)) continue;
            var actual = checker.GetNonNullableType(checker.GetTypeOfSymbol(member));
            if (actual == shown || !checker.IsTypeAssignableTo(actual, shown)) continue;
            var danger = shapes.SharedView(actual, shown, false);
            if (danger == null) continue;
            project.ImplicitViews.Add(new(OpKind.View) { From = T(actual), Name = T(shown).Text,
                Detail = danger.Value.Reason, Path = member.Name, Relies = Relies.ViewHolds, At = At(read) });
            return;
        }
    }

    private bool ReadsParameter(Signature signature, int index) =>
        signature.Declaration is { BodySlot: not null } body && IsFunctionLikeDeclaration(body) && OnlyReads(body, index);
}
