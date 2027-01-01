using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using View = Caldril.Shapes.View;
using TailKind = Caldril.Shapes.TailKind;
using MemberKind = Caldril.Shapes.MemberKind;
using KeyKind = Caldril.Shapes.KeyKind;
using Caldril.TypeScript.Runtime;
using Op = Caldril.Hil.Op;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private readonly HashSet<int> entryResults = [];
        private readonly HashSet<Operand> entryViews = [];

        // spec: TS-RECORD-004(1), TS-RECORD-004(2). Only the fresh result can take its
        // destination's storage. A Map that supplied the pairs stays put.
        private IrType EntryStorage(Operand.Temp result)
        {
            var uses = owner.Consumers(function, result);
            var original = TypeOf(result.Type);
            if (uses is [{ Kind: OpKind.Store, Variable: { } variable }] &&
                variable.Type.Shape?.Value.Arms.OfType<View>()
                    .Where(v => v.Tail.Kind == TailKind.Dictionary).ToArray() is [var dictionary])
            {
                entryResults.Add(result.Id);
                return owner.TypeOf(dictionary);
            }
            if (uses is [{ Kind: OpKind.Claim, Result: { } claim }] &&
                claim.Type.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Open } view] &&
                view.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text))
            {
                entryResults.Add(result.Id);
                return owner.library.MapOf(IrType.String, Any).Type;
            }
            return original;
        }

        // spec: TS-OBJECT-019(7). Keep insertion order and presence in
        // the original dictionary. Check present entries now, missing ones on read.
        private bool EntryClaim(Op op)
        {
            if (op.Operands is not [Operand.Temp input] || !entryResults.Contains(input.Id) ||
                op.Result is not { } result || result.Type.Shape?.Value.Arms.ToArray() is not [View view]) return false;
            var table = owner.TableOf(Value(input).Type)!;
            var keys = Local("keys", IrType.ArrayOf(IrType.String));
            var at = Local("index", IrType.Number);
            body.Add(Set(keys, owner.library.CollectionKeys(table, Value(input))));
            body.Add(Set(at, Num(0)));
            var allowed = view.Ordered.Select(m => Eq(At(Get(keys), Get(at)), Text(m.Key.Name))).Aggregate(False, Or);
            var message = $"Object.fromEntries has an entry whose key is not a member of '{result.Type.Text}', the type that the assertion gives the object. Leave the entry out, or name the member in the type.";
            body.Add(While(Lt(Get(at), Length(Get(keys))), IrCode.If(Not(allowed),
                new IrStatement.Trap(TrapCode.TypeMismatch, message)), Set(at, Add(Get(at), Num(1)))));
            foreach (var member in view.Ordered)
            {
                var key = Text(member.Key.Name);
                var present = owner.library.CollectionHas(table, Value(input), key);
                var held = Local("entry", Any);
                var read = owner.library.MapGet(table, Value(input), key, Presence.OrAbsent);
                var matches = new IrExpression.Let(held, read, Holds(Get(held), member.Type));
                body.Add(IrCode.If(And(present, Not(matches)), new IrStatement.Trap(TrapCode.TypeMismatch,
                    $"This value is not of type '{result.Type.Text}', which is what it is read as here.")));
            }
            results[result.Id] = Value(input);
            entryViews.Add(result);
            localValues.Add(result);
            return true;
        }

        private bool EntryRead(Op op, IrExpression source, RuntimeLibrary.Collection table, IrExpression key)
        {
            if (op.Name is not { } name || !entryViews.Contains(op.Operands[0]) ||
                op.Operands[0].TypeOf.Shape?.Value.Arms.ToArray() is not [View view]) return false;
            var member = view.Ordered.FirstOrDefault(m => m.Key.Name == name);
            if (member is null) throw new NotYetException("an undeclared dictionary member");
            var type = op.Operands[0].TypeOf.Text;
            var present = owner.library.CollectionHas(table, source, key);
            if (!member.Optional)
                body.Add(IrCode.If(Not(present), new IrStatement.Trap(TrapCode.TypeMismatch,
                    $"This object has no '{name}', which its type here, '{type}', requires. Make an entry for it, or assign it before it is read.")));
            var value = Local("entry", Any);
            body.Add(Set(value, owner.library.MapGet(table, source, key, Presence.OrAbsent)));
            var test = Holds(Get(value), member.Type);
            body.Add(IrCode.If(member.Optional ? And(present, Not(test)) : Not(test), new IrStatement.Trap(TrapCode.TypeMismatch,
                $"This value is not of type '{type}', which is what it is read as here.")));
            Gives(op, Get(value));
            return true;
        }

        // spec: TS-ARRAY-012(7). Array.from reads the length after its
        // mapper argument has been evaluated, so keep the object itself.
        private bool ArrayLikeSource(Op op)
        {
            if (op.Result is not { } result || op.Operands is not [var source] ||
                owner.Consumers(function, result) is not
                    [{ Target: Target.Library { Name: var name }, Parts: [{ Value: var input }, ..] }] ||
                input != result || name != "Array.from" && !ByteSource(name)) return false;
            // No writable alias escapes. The iterator or length is read
            // from the original object, and its items are checked on use.
            if (op.Relies is not (Relies.None or Relies.ViewHolds) ||
                Value(source).Type is not { Kind: IrTypeKind.Class or IrTypeKind.Shape, IsNullable: false }) return false;
            var saved = Local("arrayLike", Value(source).Type);
            body.Add(Set(saved, Value(source)));
            results[result.Id] = Get(saved);
            return true;
        }
    }
}
