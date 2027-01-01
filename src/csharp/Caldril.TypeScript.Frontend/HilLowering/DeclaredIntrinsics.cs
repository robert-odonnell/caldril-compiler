using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-022(5)
        private IrExpression DeclaredIntrinsic(Op op, IntrinsicFunctions.Row row)
        {
            var args = Arguments(op);
            if (args.Length != row.Written.Length) throw new NotYetException($"arguments to {row.Id}");
            for (var i = 0; i < args.Length; i++)
            {
                var (name, type) = row.Written[i];
                args[i] = type switch
                {
                    "object?" => Fit(args[i], Any),
                    "string" => Fit(args[i], IrType.String),
                    "array<string>" => Fit(args[i], IrType.ArrayOf(IrType.String)),
                    IntrinsicFunctions.FiberEntry => FiberEntry(args[i]),
                    "array<u8>" => Bytes(IntrinsicId.ByteStorageToBytes, IrType.Bytes, Fit(args[i], owner.ByteType(ByteViewKind.Uint8Array))),
                    // spec: TS-ROLE-003(15)
                    "i32" => new IrExpression.CheckedInt32(Fit(args[i], IrType.Number),
                        $"{((Target.Package)op.Target!).Name}: argument '{name}' must be an integer from -2147483648 to 2147483647, not ", false),
                    "f64" => Fit(args[i], IrType.Number),
                    "bool" => Fit(args[i], IrType.Boolean),
                    "bigint" => Fit(args[i], IrType.BigInt),
                    _ => throw new NotYetException($"the {type} argument of {row.Id}"),
                };
            }
            if (row.Id is IntrinsicId.BigIntParse)
                return IntrinsicResult(row.Id, args);
            if (row.Id == IntrinsicId.ServiceRequest) return RequestService(args);
            if (row.Id == IntrinsicId.StringToUtf8) return ByteView(Intrinsic(row.Id, IrType.Bytes, args));
            if (row.Id == IntrinsicId.StringFromUtf8)
            {
                // Check the bytes before exposing the text to the program.
                var text = Local("decoded", IrType.String);
                return new IrExpression.Sequence([Set(text, Intrinsic(row.Id, IrType.String, args)),
                    Do(CodePointCount(Get(text), Num(0), IrCode.ByteLength(Get(text))))], Get(text));
            }
            return row.Result switch
            {
                "T" when row.Id == IntrinsicId.ProviderCreate => Intrinsic(row.Id, IrType.Object, args),
                "object?" => Intrinsic(row.Id, Any, args),
                "i32" => new IrExpression.Int32ToNumber(Intrinsic(row.Id, IrType.Int32, args)),
                "i64" => new IrExpression.Convert(Intrinsic(row.Id, IrType.I64, args), IrType.Number),
                "void" => Intrinsic(row.Id, IrType.Void, args),
                "bool" => Intrinsic(row.Id, IrType.Boolean, args),
                "string" => Intrinsic(row.Id, IrType.String, args),
                "string?" => Intrinsic(row.Id, IrType.String.OrNull(), args),
                "bigint?" => Intrinsic(row.Id, IrType.BigInt.OrNull(), args),
                "array<f64>?" => Intrinsic(row.Id, IrType.ArrayOf(IrType.Number).OrNull(), args),
                _ => throw new NotYetException($"the result of {row.Id}"),
            };
        }

        // spec: CMP-HIL-022(5). The VM passes the token and expects an i32 exit code.
        private IrExpression.Closure FiberEntry(IrExpression action)
        {
            var callback = Fit(action, owner.Signature([], IrType.Void));
            return Worker("<>fiber", [IrType.I32], IrType.I32, [callback], (code, held, _) =>
            {
                code.body.Add(Do(new IrExpression.CallValue(held[0], [], IrType.Void)));
                return IrScalars.I32(0);
            });
        }

        // spec: TS-ROLE-003(11). Unpack the result only after testing
        // success.
        // spec: CMP-HIL-022(6)
        private IrExpression.Sequence IntrinsicResult(IntrinsicId id, IrExpression[] args)
        {
            var reply = Local("result", IrType.Object);
            var type = IrType.BigInt;
            var identity = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.BigInt);
            var witness = new IrExpression.TypeWitness(new ModuleTypeReference.Closed(new(identity, ModuleNullability.NonNullable)),
                RuntimeTypeIdPurpose.ExactType);
            var call = Intrinsic(id, IrType.Object, args);
            var value = Intrinsic(IntrinsicId.ResultGetTyped, type, witness, Get(reply));
            IrExpression error = new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.ResultError, IrType.Int32, Get(reply)));
            return new([Set(reply, call)], Cond(Intrinsic(IntrinsicId.ResultOk, IrType.Boolean, Get(reply)),
                Fit(value, IrType.Object), Fit(error, IrType.Object)));
        }

        private IrExpression.Narrow ByteView(IrExpression bytes) =>
            new IrExpression.Narrow(Bytes(IntrinsicId.ByteStorageFromBytes, IrType.Object, bytes), owner.ByteType(ByteViewKind.Uint8Array));

        // spec: VM-CAP-002(1). Finish every argument before acquiring the capability.
        private IrExpression.Sequence RequestService(IrExpression[] args)
        {
            var saved = args.Select(arg => Local("request", arg.Type)).ToArray();
            var service = Intrinsic(IntrinsicId.ServiceBind, IrType.Settlement,
                Intrinsic(IntrinsicId.GrantLookup, IrType.Settlement, Get(saved[0])), Get(saved[1]), Get(saved[2]));
            var result = Local("reply", IrType.Object);
            var request = Intrinsic(IntrinsicId.ServiceRequest, IrType.Object, service, Get(saved[3]), Get(saved[4]), Get(saved[5]));
            var bytes = new ModuleTypeIdentity.Array(new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.UInt8), ModuleNullability.NonNullable));
            var witness = new IrExpression.TypeWitness(new ModuleTypeReference.Closed(new(bytes, ModuleNullability.NonNullable)), RuntimeTypeIdPurpose.ExactType);
            var value = ByteView(Intrinsic(IntrinsicId.ResultGetTyped, IrType.Bytes, witness, Get(result)));
            var error = new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.ResultError, IrType.Int32, Get(result)));
            return new IrExpression.Sequence([.. saved.Zip(args, Set), Set(result, request)],
                Cond(Intrinsic(IntrinsicId.ResultOk, IrType.Boolean, Get(result)), Fit(value, IrType.Object), Fit(error, IrType.Object)));
        }
    }
}
