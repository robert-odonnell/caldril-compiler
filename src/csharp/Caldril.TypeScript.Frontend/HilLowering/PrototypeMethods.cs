using Caldril.Backend.Ir;
using Op = Caldril.Hil.Op;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<string, int> prototypeLengths = new(StringComparer.Ordinal);

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-014(1). Reading a method evaluates the base
        // but does not save it in the function. A plain call checks
        // its missing receiver after evaluating all the arguments.
        private IrExpression? PrototypeMethod(Op op, IrType expected)
        {
            if (op.Operands is not [var source] || op.Name is not { } name) return null;
            if (source is Caldril.Hil.Operand.Constant { Kinds: Caldril.Hil.Kinds.String or Caldril.Hil.Kinds.Number } literal)
                return Unbound(literal.Kinds == Caldril.Hil.Kinds.String ? "String" : "Number", name, expected);
            if (source.TypeOf.Shape?.Value is not { } shape) return null;
            var arms = shape.Arms.Where(a => a != Ty.Null && a != Ty.Undefined).ToArray();
            if (arms is [var arm] && Prototype(arm) is { } family)
            {
                // spec: TS-FUNCTION-009(5). A direct user may
                // take the same method through a different signature.
                // Keep the original entry until it reaches that user.
                if (op.Result is { } result && owner.StepsOf(function)
                    .Where(s => s.Uses.Contains(result)).ToArray() is [var use] &&
                    (use.Kind == Caldril.Hil.OpKind.Return ||
                     use.Kind == Caldril.Hil.OpKind.Store && use.Variable is { } local && DirectCalls(local)))
                    localValues.Add(result);
                return Unbound(family, name, expected);
            }
            // spec: TS-OBJECT-002(14). A string and a record can
            // have the same key. Select the actual function at read.
            if (arms.Length != 2 || !arms.Contains(Ty.String)) return null;
            var other = arms.First(t => t != Ty.String);
            var value = Fit(Receiver(source), Any);
            var text = Fit(Unbound("String", name, expected), Any);
            IrExpression alternative;
            if (other is Sequence) alternative = Fit(Unbound("Array", name, expected), Any);
            else if (other is View view && view.Ordered.Any(m => m.Key.Name == name))
            {
                var method = owner.MethodProperty(name, owner.Signature([], Any));
                alternative = new IrExpression.ShapeGet(owner.Project(value, method, here), name, Any);
            }
            else return null;
            return Cond(Is(value, IrTypeOfKind.String), text, alternative);
        }

        private static string? Prototype(Ty type) => type switch
        {
            Sequence => "Array",
            _ when type == Ty.Number => "Number",
            _ when type == Ty.String => "String",
            HilShapes.Builtin { Name: "ReadonlySet" } => "Set",
            HilShapes.Builtin { Name: "ReadonlyMap" } => "Map",
            HilShapes.Builtin { Name: "Set" or "Map" or "Promise" or "Date" or "RegExp" } builtin => builtin.Name,
            HilShapes.Builtin builtin when ByteKind(builtin.Name, out var kind) && kind.IsTypedArray() => "TypedArray",
            _ => null,
        };

        private IrExpression.GetField Unbound(string family, string method, IrType expected)
        {
            var name = family + ".prototype." + method;
            if (owner.globalConversions.TryGetValue(name, out var slot))
                return new(State, slot, owner.fields[slot].Type);

            var message = family switch
            {
                "Map" or "Set" or "Number" => "Expected " + family,
                "String" => "Expected a string receiver",
                "Array" => "Cannot convert undefined to object",
                "Promise" => "Expected a promise",
                _ => "Expected an object",
            };
            // spec: CMP-HIL-014(1). A missing receiver throws
            // before the method consults its arguments. No fixed
            // argument or rest pack has to enter this body.
            var declared = expected.Kind == IrTypeKind.Function ? owner.signatures[expected.Index] : null;
            owner.prototypeLengths[name] = declared?.Parameters.Length ?? 1;
            var result = declared?.Result ?? Any;
            var signature = owner.Signature([], result);
            var env = owner.classes.Count;
            var id = owner.Reserve();
            owner.classes.Add(new(name, null, [], [], ClosureBody: id));
            var self = new IrLocal(0, "this", IrType.Of(env));
            owner.functions[id] = new(name, IrFunctionKind.Closure, env, 0,
                [self], result, [owner.TypeError(Text(message))]);
            slot = owner.LibrarySlot(name, new IrExpression.Closure(env, [], signature.Index));
            return new(State, slot, signature);
        }
    }
}
