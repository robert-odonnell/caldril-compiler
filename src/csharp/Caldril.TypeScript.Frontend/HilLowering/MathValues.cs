using Caldril.Backend.Ir;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-LIBRARY-006(8). A method taken by a pattern or an
        // alias is the same function as a direct read of the global.
        private IrExpression.GetField MathMethod(string name)
        {
            if (!owner.globalConversions.TryGetValue(name, out var slot))
            {
                var method = name[5..];
                var variadic = method is "min" or "max" or "hypot";
                var code = owner.Reserve();
                var env = owner.classes.Count;
                owner.classes.Add(new("<>" + name, null, [], [], ClosureBody: code));
                var receiver = new IrLocal(0, "this", IrType.Of(env));
                var first = new IrLocal(1, "x", variadic ? IrType.ArrayOf(IrType.Number).OrNull() : IrType.Number);
                IrExpression Pack() => Cond(new IrExpression.IsNull(Get(first)), ArrayOf(IrType.Number), new IrExpression.Narrow(Get(first), first.Type.NonNull()));
                var second = new IrLocal(2, "y", IrType.Number);
                IrLocal[] args = method == "random" ? [] : method is "pow" or "atan2" or "imul" ? [first, second] : [first];
                var result = method switch
                {
                    "min" => owner.library.MinOf(Pack()),
                    "max" => owner.library.MaxOf(Pack()),
                    "hypot" => owner.library.Hypot(Pack()),
                    _ => MathResult(method, [.. args.Select(Get)]),
                };
                owner.functions[code] = new IrFunction("<>" + name, IrFunctionKind.Closure, env, args.Length,
                    [receiver, .. args], IrType.Number, [Return(result)]);
                var type = owner.Signature([.. args.Select(a => a.Type)], IrType.Number, variadic);
                slot = owner.LibrarySlot(name, new IrExpression.Closure(env, [], type.Index));
            }
            return new(State, slot, owner.fields[slot].Type);
        }

        private IrExpression MathResult(string method, IrExpression[] args)
        {
            if (args.Any(a => a.Type != IrType.Number) || args.Length != (method == "random" ? 0 : method is "atan2" or "pow" or "imul" ? 2 : 1))
                throw new NotYetException("Math on values that need conversion");
            var lib = owner.library;
            return method switch
            {
                "round" => lib.Round(args[0]),
                "abs" => lib.Abs(args[0]),
                "sign" => lib.Sign(args[0]),
                "imul" => lib.Imul(args[0], args[1]),
                "clz32" => lib.Clz32(args[0]),
                "fround" or "f16round" => lib.RoundBinary(args[0], method == "f16round"),
                _ when RuntimeLibrary.MathIntrinsics.ContainsKey(method) => RuntimeLibrary.MathFunction(method, args),
                _ => throw new NotYetException("Math." + method),
            };
        }
    }
}
