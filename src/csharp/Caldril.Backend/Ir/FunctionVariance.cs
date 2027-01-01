namespace Caldril.Backend.Ir;

// spec: VM-VER-017(3). The closure handle never changes. A call can
// drop extra arguments, discard its result or box a scalar at the edge
// selected by the exposed signature and the signature at the call.
public static class FunctionVariance
{
    // The program supplies its class chain, the class behind a constructed type,
    // and whether two views have one key.
    public sealed record Relations(Func<int, int, bool> DerivesFrom, Func<int, int, bool> SameKey,
        Func<IrType, int, bool>? ListsResultShape = null, Func<int, int>? ConstructedClass = null);

    // Whether a closure of function type `closure` is callable through function type `through`.
    public static bool CallableThrough(IReadOnlyList<IrFunctionType> types, int closure, int through, Relations relations) =>
        CallableThrough(types, closure, through, relations, 0);

    private static bool CallableThrough(IReadOnlyList<IrFunctionType> types, int closure, int through, Relations relations, int depth)
    {
        if (closure == through)
            return true;
        if (depth > 32 || (uint)closure >= (uint)types.Count || (uint)through >= (uint)types.Count)
            return false;
        var source = types[closure];
        var target = types[through];
        for (var position = 0; position < source.Parameters.Length; position++)
        {
            if (position >= target.Parameters.Length)
            {
                if (!source.Parameters[position].IsNullable) return false;
                continue;
            }
            if (!EntersAtCall(types, target.Parameters[position], source.Parameters[position], relations, depth + 1))
                return false;
        }
        if (target.Result == IrType.Void)
            return true;
        if (source.Result.Kind is IrTypeKind.Class or IrTypeKind.Constructed or IrTypeKind.Foreign && !source.Result.IsNullable && target.Result.IsShape && !target.Result.IsNullable)
            return relations.ListsResultShape?.Invoke(source.Result, target.Result.Index) == true;
        return source.Result != IrType.Void && EntersAtCall(types, source.Result, target.Result, relations, depth + 1);
    }

    private static bool EntersAtCall(IReadOnlyList<IrFunctionType> types, IrType value, IrType slot, Relations relations, int depth)
    {
        if (value == slot)
            return true;
        if ((value == IrType.Number || value == IrType.Boolean) && slot.Kind == IrTypeKind.Object)
            return true;
        if (value.Kind == IrTypeKind.Object &&
            slot.Kind is IrTypeKind.Boolean or IrTypeKind.Number or IrTypeKind.String or IrTypeKind.Class or IrTypeKind.Function)
            return true;
        if (!value.IsReference || !slot.IsReference || value.IsNullable && !slot.IsNullable)
            return false;
        return slot.Kind is IrTypeKind.Object or IrTypeKind.Handle ||
            value.NonNull() == slot.NonNull() ||
            value.Kind == IrTypeKind.Class && slot.Kind == IrTypeKind.Class && relations.DerivesFrom(value.Class, slot.Class) ||
            value.Kind == IrTypeKind.Constructed && slot.Kind == IrTypeKind.Class &&
                relations.ConstructedClass is { } constructedClass && relations.DerivesFrom(constructedClass(value.Index), slot.Class) ||
            value.Kind == IrTypeKind.Shape && slot.Kind == IrTypeKind.Shape && relations.SameKey(value.Index, slot.Index) ||
            value.Kind == IrTypeKind.Function && slot.Kind == IrTypeKind.Function &&
                CallableThrough(types, value.Index, slot.Index, relations, depth + 1);
    }
}
