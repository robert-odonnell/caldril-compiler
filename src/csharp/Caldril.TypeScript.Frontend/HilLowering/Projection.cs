using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<int, Place> projections = [];
    private readonly HashSet<int> projected = [];

    // spec: VM-LOAD-016(1). Use the linked raw-receiver witness.
    // A cast preserves the original handle, including through Object.
    private IrExpression.Narrow Project(IrExpression value, IrType view, Place at)
    {
        RequireProjection(view, at);
        return new IrExpression.Narrow(value, view) { NullMessage = $"{at}: expected {views[view.Index].DebugName}" };
    }

    private void RequireProjection(IrType view, Place at)
    {
        if (views[view.Index] is null) throw new NotYetException("an incomplete structural type");
        if (projected.Add(view.Index)) projections.Add(view.Index, at);
    }

    // Each projection contributes a witness for each concrete layout.
    // Compiling a method can add layouts after the first round, so match
    // every view with the ones it has not seen. No function searches a
    // list of classes at run time.
    // spec: CMP-HIL-011(2)
    private readonly HashSet<(int View, int Class)> matched = [];
    private (int Views, int Classes) matchedCounts;
    private bool HasUnmatched => projections.Count != 0 && matchedCounts != (projections.Count, literals.Count + indices.Count);

    private void ProjectAll()
    {
        if (!HasUnmatched) return;
        matchedCounts = (projections.Count, literals.Count + indices.Count);
        var layouts = Ordered(literals.Concat(indices.Values));
        foreach (var (id, at) in Ordered(projections))
        {
            var shape = views[id];
            foreach (var i in layouts)
                if (matched.Add((id, i)) && HasMembers(i, shape))
                    Converts(IrType.Of(i), IrType.ShapeOf(id), at);
        }
    }

    // spec: TS-SYNTAX-014(13). The class table already includes
    // inherited accessors and replaces them with their overrides.
    private Function? Accessor(int id, string name, FunctionKind kind) =>
        slots.GetValueOrDefault(id)?.Find(m => m.Kind == kind && m.Member == name);

    private bool HasMembers(int i, IrShape shape)
    {
        var fields = classes[i].Fields;
        return shape.Members.All(member => member.Kind == IrShapeMemberKind.Method
            // spec: CMP-HIL-011(2). Extra keys cannot replace a known
            // data slot with a different calling convention.
            ? member.Declared != null && (openCopies.Contains(i) && !fields.Any(f => f.Name == member.Name) ||
                fields.Any(f => f.Name == member.Name && f.Type.Kind == IrTypeKind.Object)) ||
                Accessor(i, member.Name, FunctionKind.Getter) is { } reader && Result(reader).Kind == IrTypeKind.Function ||
                slots.GetValueOrDefault(i)?.Any(m => m.Member == member.Name && m.Kind == FunctionKind.Method &&
                    CanReturn(Result(m), member.Type)) == true ||
                fields.Any(f => f.Name == member.Name && f.Type.Kind == IrTypeKind.Function &&
                    CanReturn(signatures[f.Type.Index].Result, member.Type))
            : fields.FirstOrDefault(f => f.Name == member.Name) is { } field
                // A guard can prove that an optional field is there. The reader checks it.
                ? member.Type == Any || field.Type == member.Type || field.Type.NonNull() == member.Type || field.Type.Kind == IrTypeKind.Object
                : openCopies.Contains(i) || member.IsOptional || Accessor(i, member.Name, FunctionKind.Getter) is { } getter &&
                    CanReturn(Result(getter), member.Type) || member.Declared is { Kind: IrTypeKind.Function } &&
                    slots.GetValueOrDefault(i)?.Any(m => m.Member == member.Name && m.Kind == FunctionKind.Method) == true);

        // spec: TS-PATTERN-006(26). A method returning an array cannot
        // provide the number slot of a different closed use of the same view.
        static bool CanReturn(IrType result, IrType slot) =>
            slot.Kind is not (IrTypeKind.Number or IrTypeKind.String or IrTypeKind.Boolean) ||
            result.Kind == IrTypeKind.Object || result.Kind == slot.Kind;
    }
}
