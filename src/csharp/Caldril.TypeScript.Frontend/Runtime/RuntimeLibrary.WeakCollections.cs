using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

public sealed partial class RuntimeLibrary
{
    // INTRINSIC-008(4)
    private static IrExpression WeakTable(string operation, IrType result, params IrExpression[] arguments) =>
        Intrinsic(operation switch
        {
            "create" => IntrinsicId.WeakTableNew,
            "get" => IntrinsicId.WeakTableGet,
            "set" => IntrinsicId.WeakTableSet,
            "has" => IntrinsicId.WeakTableHas,
            "remove" => IntrinsicId.WeakTableDelete,
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Not a weak-table operation."),
        }, result, arguments);

    // A private table used by the compiler's function adapters.
    internal static IrExpression NewWeakTable() => WeakTable("create", IrType.Object);

    internal static IrExpression WeakEntry(IrExpression table, IrExpression key) => WeakTable("get", IrType.Object.OrNull(), table, key);

    internal static IrExpression WeakEntrySet(IrExpression table, IrExpression key, IrExpression value) => WeakTable("set", IrType.Void, table, key, value);

    private static IrExpression.GetField WeakHandle(IrExpression collection) => Field(collection, 0, IrType.Object);

    private IrExpression WeakLookup(string operation, IrExpression collection, IrExpression key) =>
        WeakRead(operation, IrType.Boolean, collection, key);

    // A key that may be a promise is looked for as every type that it is used at (IrExpression.WeakKey).
    private IrExpression WeakRead(string operation, IrType result, IrExpression collection, IrExpression key) => MayBeTask(key.Type)
        ? Invoke("weak." + operation, result, [WeakHandle(collection), Present(key, IrType.Object)], f =>
        {
            var table = f.Parameter("table", IrType.Object);
            var k = f.Parameter("key", IrType.Object);
            return [Return(WeakTable(operation, result, Get(table), new IrExpression.WeakKey(Get(table), Get(k))))];
        })
        : WeakTable(operation, result, WeakHandle(collection), Present(key, IrType.Object));

    private static bool MayBeTask(IrType key) => key.IsTypeParameter || key.Kind is IrTypeKind.Object or IrTypeKind.Task || key.IsShape;

    private IrExpression WeakGet(IrExpression collection, IrExpression key, IrType result)
    {
        var value = WeakRead("get", IrType.Object.OrNull(), collection, key);
        return result == value.Type ? value : new IrExpression.Narrow(value, result);
    }

    // VM-GC-006: only the opaque table holds the key and boxed value.
    // A WeakSet needs presence only, so its value is always null.
    private IrExpression WeakInsert(Collection c, IrExpression collection, IrExpression key, IrExpression value) =>
        TableCall(c, CollectionName(c, "insert"), c.Type, [collection, key, value], (f, c) =>
        {
            var table = f.Parameter("collection", c.Type);
            var k = f.Parameter("key", c.Key);
            var v = f.Parameter("value", c.Value);
            var payload = c.IsMap ? Present(Get(v), IrType.Object.OrNull()) : new IrExpression.Null(IrType.Object.OrNull());
            return [
                Do(WeakTable("set", IrType.Void, WeakHandle(Get(table)), MayBeTask(c.Key)
                    ? new IrExpression.WeakKey(WeakHandle(Get(table)), Present(Get(k), IrType.Object)) : Present(Get(k), IrType.Object), payload)),
                Return(Get(table)),
            ];
        });
}
