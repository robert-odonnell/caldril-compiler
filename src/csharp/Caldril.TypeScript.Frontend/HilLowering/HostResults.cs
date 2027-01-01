using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
        {
        private bool Imported(Op op, object use)
        {
            if (owner.project == null) return false;
            if (use is Target.Package intrinsic && owner.project.Intrinsics.TryGetValue(intrinsic, out var row))
            {
                Gives(op, DeclaredIntrinsic(op, row));
                return true;
            }
            var operation = use is Target.Package package
                ? owner.project.NativeCalls.GetValueOrDefault(package)
                : owner.project.NativeProperties.GetValueOrDefault(op);
            if (operation == null) return false;
            var host = HostResult(op, operation);
            if (op.Kind is OpKind.Write or OpKind.WriteAt) body.Add(Do(host));
            else Gives(op, host);
            return true;
        }

        // spec: CMP-NATIVE-003(1), CMP-HIL-025(3). All argument
        // expressions have already run as HIL steps. Copy at the call,
        // and check required references before they enter the program.
        private IrExpression HostResult(Op op, NativeOperation operation)
        {
            IrExpression[] args = op.Kind switch
            {
                OpKind.Read when operation.Parameters.Length == 1 => [Text(op.Name!)],
                OpKind.Write when operation.Parameters.Length == 2 => [Text(op.Name!), Value(op.Operands[1])],
                OpKind.Write or OpKind.ReadAt => [Value(op.Operands[1])],
                OpKind.WriteAt => [Value(op.Operands[1]), Value(op.Operands[2])],
                OpKind.Read or OpKind.Global => [],
                OpKind.Call when operation.Rest => NativeRestArguments(op, operation),
                _ => Arguments(op),
            };
            var result = operation.Result;
            var target = result.Kind == NativeKind.Void ? IrType.Void :
                op.Result != null ? TypeOf(op.Result.Type) : owner.TypeOf(owner.NativeLanguage(result));
            // A binding with a default can have a non-optional result type.
            // Keep the absent read until HIL has chosen the default branch.
            if (result.Absent && !target.IsNullable)
                target = owner.TypeOf(owner.NativeLanguage(result));
            return InvokeNative(operation, operation.HasReceiver ? Receiver(op.Operands[0]) : null, args, target);
        }

        // A rest parameter is one array or fixed tuple in the host ABI.
        // Gather preserves the order of variable-length spreads.
        private IrExpression[] NativeRestArguments(Op op, NativeOperation operation)
        {
            var last = operation.Parameters.Length - 1;
            var rest = owner.TypeOf(owner.NativeLanguage(operation.Parameters[last].Value));
            if (op.Parts.Take(last).Any(part => part.Kind != PartKind.Item))
            {
                var fixedArgs = Arguments(op);
                var item = rest.ElementType();
                return [.. fixedArgs.Take(last), ArrayOf(item, [.. fixedArgs.Skip(last).Select(value => Fit(value, item))])];
            }
            var tail = new Op(OpKind.Array) { Parts = [.. op.Parts.Skip(last)] };
            return [.. Enumerable.Range(0, last).Select(i => i < op.Parts.Count ? Argument(op.Parts[i].Value) : new IrExpression.Null(Any)),
                Gather(tail, rest)];
        }

        private IrExpression InvokeNative(NativeOperation operation, IrExpression? instance, IrExpression[] args, IrType target)
        {
            var method = owner.RegisterNative(operation);
            var name = operation.IsFactory ? $"create<{operation.Owner.Name}>()" : method.Target.Contract.Symbol;
            if (args.Length < method.Required || args.Length > method.Parameters.Length)
                throw new NotYetException($"the argument count of {name}");
            List<IrExpression> passed = [];
            if (method.Receiver is { } receiver) passed.Add(Fit(instance!, receiver));
            for (var position = 0; position < method.Parameters.Length; position++)
            {
                var slot = method.Parameters[position];
                if (position >= args.Length && !slot.IsNullable) throw new NotYetException($"a required argument of {name}");
                var supplied = position < args.Length ? args[position] : new IrExpression.Null(Any);
                var parameter = operation.Parameters[position];
                passed.Add(NativeCopy(true, supplied, parameter.Value, slot,
                    NativePath.Start($"The parameter '{parameter.Name}' of the native method '{name}'")));
            }

            var call = new IrExpression.Call(method.Target, [.. passed], method.Result);
            if (method.Result == IrType.Void) return call;
            return NativeCopy(false, Given(call, $"The native method '{name}' returned no value."), operation.Result,
                target, NativePath.Start($"The result of the native method '{name}'"));
        }
    }
}
