using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<int, int> countReaders = [];

    // spec: TS-LINK-011(2). The type argument may be erased in a base
    // class. Test the actual closed collection before reading its size.
    private void CountReaders()
    {
        foreach (var (layout, id) in countReaders)
        {
            var source = new IrLocal(0, "source", Any);
            List<IrStatement> body = [];
            for (var i = 0; i < applications.Count; i++)
            {
                var type = IrType.ConstructedOf(i);
                if (applications[i].Class != layout || ContainsParameter(type)) continue;
                var table = TableOf(type)!;
                var size = RuntimeLibrary.CollectionSize(table, new IrExpression.Narrow(Get(source), type));
                var guard = new IrExpression.HasType(Get(source), type);
                body.Add(IrCode.If(guard, Return(size)));
            }
            body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, "expected a collection"));
            functions[id] = new("<>size" + id, IrFunctionKind.Free, null, 1, [source], IrType.Number, [.. body]);
        }
    }

    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<int, int> countSources = [];

        // spec: TS-ASSIGN-027(3). A generic method can return the same
        // table for several instantiations. Check the declared table and
        // narrow the value returned by get, never the table itself.
        private IrType TableResult(IrExpression value, Operand.Temp result, IrType expected)
        {
            // spec: TS-ASSIGN-024(14). A field can expose the erased
            // table directly. A spread copies and checks its keys.
            var actual = value.Type;
            if (value is IrExpression.ShapeCall call &&
                owner.views[call.Target.Type.Index].Member(call.Member)?.Declared is { } declared)
                actual = declared;
            if (actual is not { Kind: IrTypeKind.Constructed, IsNullable: false } || actual == expected ||
                owner.applications[actual.Index].Class != owner.applications[expected.Index].Class ||
                !owner.applications[actual.Index].Arguments.Any(t => t.Kind == IrTypeKind.Object))
                return expected;
            return owner.Consumers(function, result).All(step =>
                step.Kind == OpKind.Array && owner.TableOf(actual) is { IsMap: false } &&
                    step.Parts.Where(p => p.Value == result).All(p => p.Kind == PartKind.Spread) ||
                step.Operands is [var receiver] && receiver == result && step.Parts.All(p => p.Value != result) &&
                    (step is { Kind: OpKind.Read, Name: "size" } ||
                        step.Target is Target.Library { Name: "Map.get" or "ReadonlyMap.get" or "Map.has" or "ReadonlyMap.has" or
                            "Set.has" or "ReadonlySet.has" }))
                ? actual : expected;
        }

        private bool CollectionRead(Operand.Temp result, IrType storage)
        {
            var uses = owner.Consumers(function, result);
            // spec: TS-ASSIGN-024(8). An erased field can carry several
            // dictionary layouts. The key reader checks the actual one.
            if (result.Type.Shape?.Value.Arms.ToArray() is
                [Caldril.Shapes.View { Tail.Kind: Caldril.Shapes.TailKind.Dictionary } dictionary] &&
                dictionary.Facts.DictionaryBound!.Arms.Contains(Caldril.Shapes.Ty.Unknown) &&
                uses.All(s => s is { Kind: OpKind.ReadAt, Operands: [var source, _] } && source == result))
                return true;
            if (result.Type.Shape?.Value.Arms.Any(t => t is Hil.HilShapes.Builtin) != true)
                return false;
            if (uses is not [{ Kind: OpKind.Read, Name: "size" }]) return false;
            var layout = owner.applications[storage.Index].Class;
            if (!owner.countReaders.TryGetValue(layout, out var id))
                owner.countReaders.Add(layout, id = owner.Reserve());
            countSources.Add(result.Id, id);
            return true;
        }
    }
}
