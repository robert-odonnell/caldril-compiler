using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-011(4), TS-OBJECT-001(6). A library receiver has
        // no user method witness. Dispatch on its actual representation
        // and keep each arm's setup and conversions inside that branch.
        private bool BuiltinUnion(Op op, IrExpression receiver, string name, IrExpression[]? args)
        {
            if (op.Operands[0].TypeOf.Shape?.Value.Arms.ToArray() is not { Length: > 1 } arms) return false;
            var types = arms.Where(a => a is Caldril.Shapes.Atom { Tag: Caldril.Shapes.Kind.String } ||
                a is Hil.HilShapes.Builtin b && (b.Name is "Map" or "ReadonlyMap" or "Set" or "ReadonlySet" ||
                    ByteKind(b.Name, out var k) && k.IsTypedArray())).Select(owner.TypeOf).Distinct().ToArray();
            if (types.Length == 0) return false;
            var held = Local("receiver", receiver.Type);
            var input = Get(held);
            IrExpression answer;
            if (args == null) answer = OpenProperty(KeyAction.Read, input, Text(name));
            else
            {
                var view = owner.UnionCall(name, args.Length);
                answer = Through(owner.Project(input, view, here), name, args);
            }
            foreach (var type in types)
            {
                var target = new IrExpression.Narrow(input, type);
                var outer = body;
                body = [];
                try
                {
                    IrExpression value;
                    if (type == IrType.String) value = TextOperation(name, target, args ?? []);
                    else if (owner.TableOf(type) is { } table)
                        value = args == null ? RuntimeLibrary.CollectionSize(table, target) : TableMethod(op, target, table, args);
                    else if (owner.ByteKind(type) is { } kind)
                        value = args == null ? ByteMember(target, kind, name) : ByteMethod(op, target, kind, name, args);
                    else continue;
                    var result = BoxResult(value);
                    if (body.Count != 0) result = new IrExpression.Sequence([.. body], result);
                    IrExpression test = type == IrType.String ? Is(input, IrTypeOfKind.String) :
                        type.Kind == IrTypeKind.Constructed ? new IrExpression.InstanceOfGeneric(input, type) :
                        new IrExpression.HasType(input, type);
                    answer = Cond(test, result, answer);
                }
                catch (NotYetException)
                {
                    // A method outside the library lowering can still
                    // be supplied by the structural arm of this union.
                    // Retain its ordinary checked dispatch.
                }
                finally { body = outer; }
            }
            Gives(op, new IrExpression.Let(held, receiver, answer));
            return true;
        }
    }
}
