using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-FUNCTION-011(3). A union can combine fixed,
        // optional and rest parameters. Save the supplied positions
        // once and unpack them through the selected call signature.
        private bool CallAlternatives(Op op)
        {
            if (op.Target is not Target.Value { Held: var source } ||
                source.TypeOf.Shape?.Value.Arms.OfType<HilShapes.Callable>().ToArray() is not [_, _, ..] alternatives ||
                Value(source) is not { Type.Kind: IrTypeKind.Object } callable) return false;
            var callee = Local("callee", Any);
            body.Add(Set(callee, Fit(callable, Any)));
            var pack = Local("arguments", IrType.ArrayOf(Any));
            body.Add(Set(pack, Gather(op, pack.Type)));
            IrExpression called = new IrExpression.Trap(Any, TrapCode.TypeMismatch, $"{here}: expected a compatible function");
            // spec: TS-FUNCTION-009(33). A wider argument list
            // does not prove the return type of the selected body.
            var output = owner.CallResult(Caldril.Shapes.Ty.Or(alternatives.Select(arm => arm.Result)));
            var signatures = alternatives.Select(arm =>
            {
                var actual = owner.TypeOf(arm);
                return output.Kind == IrTypeKind.Object && owner.signatures[actual.Index].Result != IrType.Void
                    ? owner.Signature(owner.signatures[actual.Index].Parameters, output, owner.rest.Contains(actual.Index))
                    : actual;
            }).Distinct().OrderBy(t => owner.signatures[t.Index].Parameters.Length).ToArray();
            // spec: TS-FUNCTION-009(26). After linking, either signature
            // can be tried first. A rest method must not be invoked through
            // the optional arm with undefined in place of its array.
            IrExpression? packed = null;
            if (signatures.Any(t => !owner.rest.Contains(t.Index)))
                foreach (var signature in signatures.Where(t => owner.rest.Contains(t.Index)))
                {
                    // Register each implementation. They share one marker.
                    var marker = owner.RestEntry(signature.Index);
                    packed ??= new IrExpression.HasType(Get(callee), marker);
                }
            foreach (var type in signatures)
            {
                var arm = new IrExpression.Narrow(Get(callee), type);
                var result = SpreadApply(arm, Get(pack));
                IrExpression fits = new IrExpression.HasType(Get(callee), type);
                // A function whose optional place accepts any value also
                // accepts the packed list there. It has to be told apart.
                if (packed != null && owner.rest.Contains(type.Index))
                    fits = And(fits, Not(new IrExpression.HasType(Get(callee), owner.OrdinaryEntry())));
                else if (packed != null)
                    fits = And(fits, Not(packed));
                called = Cond(fits,
                    result is IrExpression.CallValue entry && result.Type == IrType.Void ? ObservedVoid(entry) : BoxResult(result), called);
            }
            Gives(op, called);
            return true;
        }

        // spec: TS-ASYNC-005(24), TS-ASSIGN-024(32)
        // A union of functions may keep its inputs but vary its result.
        // Check the shared call signature on the value already read.
        private IrExpression Callee(Operand source)
        {
            var value = Receiver(source);
            if (value.Type.Kind != IrTypeKind.Object) return value;
            var calls = source.TypeOf.Shape?.Value.Arms.OfType<HilShapes.Callable>().ToArray() ?? [];
            if (calls.Length == 0 && source is Operand.Temp temp &&
                owner.StepsOf(function).FirstOrDefault(op => op.Result == temp) is
                    { Kind: OpKind.Load, Variable: { } binding })
            {
                // A let without an annotation has unknown storage even
                // after a function has been assigned to it.
                var assigned = owner.AllOps.Select(p => p.Op)
                    .Where(op => op.Kind == OpKind.Store && op.Variable == binding)
                    .Select(op => op.Operands[0]).ToArray();
                // spec: TS-ASSIGN-016(5). A function operand has a
                // declaration instead of a shape. Check the saved value
                // against the common signature of its possible writers.
                if (assigned.OfType<Operand.Code>().Select(c => owner.FunctionType(c.Function)).Distinct().ToArray() is [var written] &&
                    assigned.All(a => a is Operand.Code)) return Fit(value, written);
                calls = [.. assigned.SelectMany(a => a.TypeOf.Shape?.Value.Arms.OfType<HilShapes.Callable>() ?? [])];
            }
            if (calls.Length == 0) throw new NotYetException("a call without a function signature");
            var signatures = calls.Select(owner.TypeOf).Distinct().ToArray();
            if (signatures.Length == 1) return Fit(value, signatures[0]);
            // spec: TS-FUNCTION-011(3). Keep every argument that any
            // arm needs. Shorter callees can discard the extra arguments.
            var widest = signatures.Select(t => owner.signatures[t.Index]).MaxBy(s => s.Parameters.Length)!;
            var result = owner.CallResult(Caldril.Shapes.Ty.Or(calls.Select(c => c.Result)));
            var common = owner.Signature(widest.Parameters, result, calls[0].Rest);
            if (signatures.Any(type => !CallableAs(type, common, publish: true)))
                throw new NotYetException("a union without a common call signature");
            return Fit(value, common);
        }
    }
}
