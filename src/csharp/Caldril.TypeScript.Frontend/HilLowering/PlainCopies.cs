using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-004(4). A local made of plain data and
        // used only here has no hidden keys or later insertions. Keep
        // the map for getters, optional fields and changes of order.
        private IrExpression.InitializeObject? PlainCopy(Op op, IrType type)
        {
            if (op.Kind != OpKind.Object || op.Parts.Any(p => p.Kind is not (PartKind.Member or PartKind.Spread)))
                return null;
            if (type.IsShape && op.Result!.Type.Shape?.Value.Arms.ToArray() is [Caldril.Shapes.View view])
                type = owner.Literal(view);
            if (!Plain(type)) return null;

            var layout = owner.classes[type.Index].Fields;
            List<IrFieldValue> members = [];
            foreach (var part in op.Parts)
            {
                if (part.Kind == PartKind.Member)
                {
                    if (!Put(part.Name, Value(part.Value))) return null;
                    continue;
                }
                if (part.Value is not Operand.Named { Variable: { Kind: VariableKind.Const, IsCaptured: false } local } ||
                    local.Owner != function || IsKept(local) || owner.forward.Contains(local) ||
                    Read(local) is not IrExpression.Local source || !Plain(source.Type)) return null;

                var steps = owner.StepsOf(function).ToArray();
                if (steps.Where(s => s.Variable == local && s.Kind is OpKind.Load or OpKind.Store).ToArray()
                    is not [{ Kind: OpKind.Store, Operands: [Operand.Temp made] }] ||
                    steps.Any(s => s != op && s.Uses.Contains(part.Value) || s.Kind != OpKind.Store && s.Uses.Contains(made)) ||
                    steps.FirstOrDefault(s => s.Result == made) is not { Kind: OpKind.Object } literal ||
                    literal.Parts.Any(p => p.Kind != PartKind.Member)) return null;
                var fields = owner.classes[source.Type.Index].Fields;
                if (!fields.Select(f => f.Name).SequenceEqual(literal.Parts.Select(p => p.Name))) return null;
                for (int i = 0; i < fields.Length; ++i)
                    if (!Put(fields[i].Name, new IrExpression.GetField(source, i, fields[i].Type))) return null;
            }
            return members.Count == layout.Length ? new IrExpression.InitializeObject(type.Index, [.. members]) : null;

            bool Plain(IrType record) =>
                record.Kind == IrTypeKind.Class && !record.IsNullable &&
                owner.classes[record.Index] is { IsLiteral: true } data &&
                data.Fields.All(f => f.AssignedFlag == null && f.Name != "__proto__" &&
                    (f.Type == IrType.String || f.Type == IrType.Number || f.Type == IrType.Boolean));

            bool Put(string? name, IrExpression value)
            {
                var i = members.Count;
                if (i >= layout.Length || layout[i].Name != name || layout[i].Type != value.Type) return false;
                members.Add(new(i, value));
                return true;
            }
        }
    }
}
