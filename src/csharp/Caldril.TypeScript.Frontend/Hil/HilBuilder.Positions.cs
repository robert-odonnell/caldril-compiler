using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-004(5), CMP-HIL-006(12,15). A structural length
    // field is not the length slot of an array or a string. Reading it
    // is supported. A store would bypass array and tuple length checks.
    private readonly List<(Op Call, int Parameter, Place At)> structuralLengths = [];

    private void CheckStructuralArguments(Node call, Op op)
    {
        if (op.Parts.Count == 0 || call.ArgumentsList is not { } args) return;
        Signature? signature = null;
        for (var i = 0; i < op.Parts.Count && i < args.Count && op.Parts[i].Kind == PartKind.Item; i++)
        {
            if (!op.Parts[i].Value.TypeOf.May(Kinds.Array | Kinds.String)) continue;
            var actual = TypeAt(args[i]);
            if (!ArmsOf(actual).Exists(t => checker.IsArrayOrTupleType(t) || (t.Flags & TypeFlags.StringLike) != 0)) continue;
            if ((signature ??= checker.GetResolvedSignatureAt(call)) == null) return;
            if (checker.TryGetTypeAtPosition(signature.Target ?? signature, i) is not { } expected) continue;
            var bound = checker.GetBaseConstraintOfType(expected) ?? expected;
            if ((bound.Flags & TypeFlags.Object) == 0 || checker.IsArrayOrTupleType(bound) ||
                checker.GetPropertyOfType(bound, "length") is not { } length || checker.IsReadonlySymbol(length)) continue;
            structuralLengths.Add((op, i, At(args[i])));
        }
    }

    private void CheckStructuralStores(Program program)
    {
        if (structuralLengths.Count == 0) return;
        var stores = new ParameterWrites();
        foreach (var (call, position, at) in structuralLengths)
        {
            var writes = call.Target switch
            {
                Target.One one => Changes(one.Function),
                Target.OneOf many => many.Functions.Any(Changes),
                Target.Value value when stores.FunctionOf(value.Held) is { } code => Changes(code),
                _ => false,
            };
            if (writes)
                program.Refused.Add((at, "Caldril cannot yet compile a write to an array or string length through a structural parameter. " +
                    "Give the parameter an array type or use a readonly length and return a new value."));

            bool Changes(Function f) => stores.Of(f).Any(store => store.Object == position && store.Member == "length");
        }
    }

    private List<Part> ArgumentItems(Node node, Signature? parameters)
    {
        var given = node.ArgumentsList ?? [];
        // spec: CMP-HIL-006(14), CMP-HIL-009(1). Inference may choose
        // the argument's exact type for T even when the body uses T
        // through the nominal class named by its constraint.
        if (parameters?.Target?.TypeParameters is { Count: > 0 })
            foreach (var (binder, site) in checker.ConstraintSites(node))
                if (binder != null && !IsLibrary(binder))
                    CheckClassView(site.ErrorNode, site.Source, site.Target);

        // spec: CMP-HIL-006(12). The intersection used to call a union method
        // hides the wider view that one implementation has of the argument.
        if (parameters?.Composite is { IsUnion: true } union &&
            SkipParentheses(node.ExpressionSlot!).Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
            foreach (var signature in union.Signatures)
                for (var i = 0; i < given.Count && given[i].Kind != Kind.SpreadElement; i++)
                    if (checker.TryGetTypeAtPosition(signature, i) is { } accepted)
                        CheckViews(given[i], accepted, !IsOnlyRead(signature, i), ReadsParameter(signature, i));
        // A spread copies its slots, but the arrays in them are still shared.
        // Count actual tuple positions, including those before a later spread.
        var position = 0;
        var indices = given.Exists(static arg => arg.Kind == Kind.SpreadElement) ? new int[given.Count] : null;
        List<(int Index, TypeRef[] Types)>? positions = null;
        for (var i = 0; indices != null && i < given.Count; ++i)
        {
            indices[i] = position;
            if (given[i].Kind != Kind.SpreadElement) { ++position; continue; }
            var expression = given[i].ExpressionSlot!;
            if (Positions(expression) is { } items)
            {
                (positions ??= []).Add((i, [.. items.Select(T)]));
                foreach (var item in items) CheckSpread(given[i], item, position++);
            }
            else if (parameters != null && parameters.HasRestParameter() && position >= parameters.Parameters.Count - 1 &&
                checker.GetIterationTypesOfIterable(TypeAt(expression), IterationUse.Spread, null).YieldType is { } item)
                CheckSpread(given[i], item, position);
        }

        void CheckSpread(Node site, Checking.Type source, int index)
        {
            if (Project is not { IsRuntimeLibrary: false } project || parameters == null || !checker.IsArrayOrTupleType(source) ||
                checker.TryGetTypeAtPosition(parameters, index) is not { } target || source == target ||
                !checker.IsArrayOrTupleType(target) || IsOnlyRead(parameters, index) || ReadsParameter(parameters, index) ||
                shapes.SharedView(source, target, false) is not (HilShapes.IsWrittenSo, var path)) return;
            project.ImplicitViews.Add(new(OpKind.View) { From = T(source), Name = T(target).Text,
                Detail = HilShapes.IsWrittenSo, Path = path, Relies = Relies.ViewHolds, At = At(site) });
        }

        var parts = Items(given, at =>
        {
            if (parameters is null) return null;
            var index = indices?[at] ?? at;
            var place = ParameterType(parameters, index);
            if (IsOnlyRead(parameters, index) || place != null && GuardedParameter(node, parameters, at, place))
            {
                if (place != null) CheckViews(given[at], place);
                return null;
            }
            return at == 0 && place != null && shapes.ResolvesLike(parameters, given[0], place) ? null : place;
        });
        if (positions != null)
            foreach (var (i, types) in positions) parts[i] = parts[i] with { Positions = types };
        return parts;
    }

    // spec: CMP-HIL-006(12), CMP-HIL-011(4,6). A write after a
    // discriminating test is through the selected type. For an exact
    // argument, check each use of the parameter before discarding the
    // cross-arm write obligations. An open record cannot prove absence.
    private bool GuardedParameter(Node call, Signature signature, int position, Checking.Type place)
    {
        if ((place.Flags & TypeFlags.Union) == 0 || place.Types() is not [var left, var right] ||
            call.ExpressionSlot is not { Kind: Kind.Identifier } callee ||
            Named(callee) is not { Declarations: [{ Kind: Kind.FunctionDeclaration, BodySlot: { } body } declaration] } function ||
            changed.Contains(function) || declaration != signature.Declaration || declaration.TypeParameters().Count != 0 ||
            !IsOwn(function) || call.ArgumentsList is not { } args || args.Any(a => a.Kind == Kind.SpreadElement) ||
            position >= declaration.Parameters().Count || declaration.Parameters().Any(p => p.InitializerSlot != null || p.DotDotDotTokenSlot != null) ||
            declaration.Parameters()[position].Symbol() is not { } parameter || changed.Contains(parameter) ||
            TypeAt(args[position]) is not { } actual || actual != left && actual != right) return false;

        if (left.Symbol is { Flags: var flags } && (flags & SymbolFlags.Class) != 0) (left, right) = (right, left);
        if (right.Symbol is not { Declarations: [{ Kind: Kind.ClassDeclaration, HeritageClausesList: null or { Count: 0 } }] } nominal ||
            !IsOwn(nominal) || derived.ContainsKey(nominal) || left.Symbol?.Declarations is not [{ Kind: Kind.InterfaceDeclaration }] ||
            checker.GetIndexInfosOf(right).Count != 0) return false;

        // A structural alias or a subclass imported later might have
        // additional keys. Require a known allocation for the negative arm.
        if (actual == right)
        {
            var origin = SkipParentheses(args[position]);
            if (origin.Kind == Kind.Identifier && Named(origin) is
                { ValueDeclaration: { Kind: Kind.VariableDeclaration, InitializerSlot: { } initial } binding } local &&
                (GetCombinedNodeFlags(binding) & NodeFlags.Const) != 0 && !changed.Contains(local))
                origin = SkipParentheses(initial);
            if (origin.Kind != Kind.NewExpression || ClassNamed(origin.ExpressionSlot!) != nominal.ValueDeclaration)
                return false;
        }
        var guarded = false;
        var uses = new Stack<Node>([body]);
        while (uses.TryPop(out var node))
        {
            if (node.Kind == Kind.Identifier && node.Parent is { } parent && IsUse(node, parent) && Named(node) == parameter)
            {
                if (Holder(node) != declaration || parent.Kind == Kind.ShorthandPropertyAssignment) return false;
                if (Test(parent)) { guarded = true; continue; }
                var selected = TypeAt(node);
                if (Before(node, (test, yes) => Test(test) && selected == (yes ? left : right), false) == null)
                    return false;
            }
            foreach (var child in node.Children) uses.Push(child);
        }
        return guarded;

        bool Test(Node expression) => expression is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.InKeyword,
            LeftSlot: { Kind: Kind.StringLiteral } key, RightSlot: { Kind: Kind.Identifier } subject } &&
            Named(subject) == parameter && checker.GetPropertyOfType(right, key.Text) == null &&
            checker.GetPropertyOfType(left, key.Text) is { Declarations: [{ Kind: Kind.PropertySignature }] } member &&
            (member.Flags & SymbolFlags.Optional) == 0 && checker.IsReadonlySymbol(member);
    }

    // spec: TS-PATTERN-012(14). A literal can have a known number
    // of items even when its contextual type is an array.
    private Checking.Type[]? Positions(Node expression)
    {
        var type = TypeAt(expression);
        if (Checker.IsTupleType(type) && type.Target() is TupleType tuple &&
            (tuple.CombinedFlags & ElementFlags.NonRequired) == 0)
            return [.. checker.GetTypeArguments(type)];
        if (SkipParentheses(expression) is { Kind: Kind.ArrayLiteralExpression, ElementsList: { } items } &&
            items.All(static item => item.Kind is not (Kind.SpreadElement or Kind.OmittedExpression)))
            return [.. items.Select(item => TypeAt(item))];
        return null;
    }
}
