using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(50). The builder already saved the tag, each
    // attribute and each child in evaluation order. Only the fresh props
    // object and the ordinary call remain at the element's own position.
    private void ClassicElements()
    {
        Dictionary<Op, Op[]> rewritten = [];
        Dictionary<Operand, Operand> children = [];
        HashSet<Variable> initialized = [];
        Visit(function.Body);
        Commit(rewritten);

        // A const's store must have run before the element. A store in
        // another arm, or later in this one, supplies no such evidence.
        void Visit(List<Op> body)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            List<Variable>? locals = null;
            foreach (var op in body)
            {
                CompilationBudget.Checkpoint();
                foreach (var region in op.Regions) Visit(region.Body);
                if (changes.ContainsKey(op)) continue;
                if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } local, Operands: [Operand.Code] } &&
                    initialized.Add(local)) (locals ??= []).Add(local);
                if (op.Kind != OpKind.Element) continue;
                try { Element(op); }
                catch (Pause) { /* Retain the element if the signature could not be proved. */ }
            }
            if (locals != null) initialized.ExceptWith(locals);
        }

        Function? Ready(Operand input) =>
            input is Operand.Named name && !initialized.Contains(name.Variable) ? null : KnownFunction(input);

        void Element(Op op)
        {
            if (op is not { Held: { } maker, Result: { } result, Operands: [], Name.Length: > 0,
                    IsOpen: false, Detail: null, Relies: Relies.None } ||
                Ready(maker) is not { Parameters: [var first, var second, ..] } factory ||
                first.IsRest || second.IsRest || !factory.Result.Only(Kinds.Primitive) ||
                factory.Result.Shape?.Value is not { } returns || !ScalarType(returns)) return;

            Operand tag;
            if (op.Target == null)
            {
                tag = Key(op.Name);
                if (!Accepts(tag, first.Type)) return;
            }
            else
            {
                Operand? component = op.Target switch
                {
                    Target.One one => new Operand.Code(one.Function),
                    Target.Value value => value.Held,
                    _ => null,
                };
                if (component == null || Ready(component) is not { } code || !CompatibleComponent(code, first.Type)) return;
                tag = component;
            }

            List<Part> attributes = [], items = [];
            List<Member> fields = [];
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (var part in op.Parts)
            {
                var value = children.GetValueOrDefault(part.Value, part.Value);
                if (!value.TypeOf.Only(Kinds.Primitive)) return;
                if (part.Kind == PartKind.Item) items.Add(part with { Value = value });
                else if (part is { Kind: PartKind.Member, Name: { } name, Key: null } &&
                    OwnName(name) && names.Add(name) && items.Count == 0)
                {
                    attributes.Add(part with { Value = value });
                    fields.Add(new(name, HilShapes.StoredType(value)));
                }
                else return;
            }

            List<Op> steps = [];
            if (second.Type.Shape?.Value is not { } place) return;
            Operand props;
            if (fields.Count == 0)
            {
                if (!place.Arms.Contains(Ty.Null)) return;
                props = new Operand.Constant("null", Kinds.Null);
            }
            else
            {
                var row = new View(fields, Tail.Exact);
                var data = Ty.Or(place.Arms.Where(a => a != Ty.Null && a != Ty.Undefined));
                if (!DataType(data) || !Proven(Evidence.Initializes(row, data))) return;
                var layout = AttributeLayout(row, data);
                var record = Temp(new("JSX attributes", Kinds.Object) { Shape = new(() => layout) });
                steps.Add(new(OpKind.Object) { Parts = attributes, Result = record, At = op.At });
                props = record;
            }

            var position = 2;
            foreach (var child in items)
            {
                if (position >= factory.Parameters.Count) return;
                var parameter = factory.Parameters[position];
                if (parameter.IsRest)
                {
                    if (ShapeArms(parameter.Type) is not [Sequence sequence] || !ScalarType(sequence.Item) ||
                        !Proven(Evidence.Assignable(HilShapes.StoredType(child.Value), sequence.Item))) return;
                }
                else
                {
                    if (!Accepts(child.Value, parameter.Type)) return;
                    ++position;
                }
            }
            if (factory.Parameters.Skip(position).Any(p => !p.IsRest && !Accepts(Operand.Undefined, p.Type))) return;

            Dictionary<Op, Op[]> proposed = [];
            var output = result;
            if (result.Type.IsOpen)
            {
                // An unannotated JSX result supplies no evidence. The
                // factory's own result can feed a checked parent or a raw
                // observation, never an unchecked typed consumer.
                output = Temp(factory.Result);
                if (uses.GetValueOrDefault(result) is [{ Kind: OpKind.Element }])
                    children.Add(result, output);
                else if (uses.GetValueOrDefault(result) is [{ Kind: OpKind.Return } exit] &&
                    !function.IsAsync && !function.IsGenerator && Accepts(output, function.Result))
                    proposed.Add(exit, [Return(output, exit.At)]);
                else if (!Observe(result, output, proposed, rewritten)) return;
            }
            else if (result.Type.Shape?.Value is not { } expected || !ScalarType(expected) ||
                !Proven(Evidence.Assignable(returns, expected))) return;
            if (proposed.Keys.Any(changes.ContainsKey)) return;
            steps.Add(new(OpKind.Call)
            {
                Target = Target.Of(maker), Result = output, At = op.At,
                Parts = [new(PartKind.Item, null, tag), new(PartKind.Item, null, props), .. items],
            });
            rewritten.Add(op, [.. steps]);
            foreach (var pair in proposed) rewritten[pair.Key] = pair.Value;
        }
    }

    // Only the supplied attributes are present, in their original order.
    // Once their values have been checked, reserve storage for each write
    // the factory's type allows, even if the factory keeps the object.
    private static View AttributeLayout(View row, Ty destination)
    {
        var slots = destination.Arms.Cast<View>().SelectMany(v => v.Ordered).GroupBy(m => m.Key)
            .ToDictionary(g => g.Key, g => Ty.Or(g.Select(m => m.Type)));
        var given = row.Ordered.Select(m => m with { Type = slots.GetValueOrDefault(m.Key, m.Type) });
        var absent = slots.Where(p => !row.Keys.Contains(p.Key)).Select(p => new Member(p.Key, p.Value, Optional: true));
        return new View(given.Concat(absent), Tail.Exact);
    }

    private Function? KnownFunction(Operand operand)
    {
        if (operand is Operand.Named { Variable: { Kind: VariableKind.Const, Changes: false, Type.Kinds: Kinds.Function } } &&
            definitions.GetValueOrDefault(operand) is { Kind: OpKind.Store, Operands: [Operand.Code code], Relies: Relies.None })
            operand = code;
        return operand is Operand.Code { Function: { Kind: FunctionKind.Function or FunctionKind.Arrow,
            IsAsync: false, IsGenerator: false, HasDirectEval: false, ParameterSteps: 0 } target } &&
            plans.ContainsKey(target) && !target.UsesReceiver() ? target : null;
    }

    private static bool ScalarType(Ty type) => type.Arms.All(a => a is Atom
        { Tag: Kind.Number or Kind.String or Kind.Boolean or Kind.BigInt or Kind.Null or Kind.Undefined or Kind.Symbol });

    private static bool DataType(Ty type) => type.Arms.All(a => a is View { ClassName: null,
        Tail.Kind: TailKind.Open or TailKind.Exact } row && row.Ordered.All(m =>
            m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text && OwnName(m.Key.Name) && ScalarType(m.Type)));

    private static bool Accepts(Operand input, TypeRef parameter) =>
        parameter.Shape?.Value is { } expected && ScalarType(expected) &&
        Proven(Evidence.Assignable(HilShapes.StoredType(input), expected));

    // The factory may invoke a component with any argument its declared
    // callback admits. The component must accept all of them.
    private static bool CompatibleComponent(Function component, TypeRef parameter)
    {
        if (ShapeArms(parameter) is not [HilShapes.Callable { Generic: false, Rest: false } signature] ||
            component.Parameters.Count != signature.Parameters.Length ||
            component.Result.Shape?.Value is not { } result || !ScalarType(result) || !ScalarType(signature.Result) ||
            !Proven(Evidence.Assignable(result, signature.Result))) return false;
        for (int i = 0; i < component.Parameters.Count; ++i)
        {
            var input = signature.Parameters[i];
            if (component.Parameters[i] is not { IsRest: false, Type.Shape.Value: { } place } ||
                !(DataType(input) && DataType(place) || ScalarType(input) && ScalarType(place)) ||
                !Proven(Evidence.Assignable(input, place))) return false;
        }
        return true;
    }
}
