using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly List<IrConstructedType> applications = [];

    private bool ContainsParameter(IrType type) => type.IsTypeParameter ||
        type.IsArray && ContainsParameter(type.ElementType()) ||
        type.Kind == IrTypeKind.Constructed && applications[type.Index].Arguments.Any(ContainsParameter);

    private int CollectionClass(IrClass layout)
        => RuntimeClass("collections.ts", layout);

    private IrType ConstructType(int layout, ImmutableArray<IrType> args)
    {
        // A recursive view may have been reserved before its fields were
        // complete. Reopening its table must return that same application
        // even when another view now has an equivalent dispatch contract.
        var found = Find();
        if (found < 0 && args.Any(t => t.IsShape))
        {
            args = [.. args.Select(ContainerItem)];
            found = Find();
        }
        if (found >= 0) return IrType.ConstructedOf(found);
        applications.Add(new(layout, args));
        return IrType.ConstructedOf(applications.Count - 1);

        int Find() => applications.FindIndex(t => t.Class == layout && t.Arguments.SequenceEqual(args));
    }

    private IrType Builtin(HilShapes.Builtin type) => (type.Name, type.Arguments) switch
    {
        ("Console" or "Math" or "JSON" or "globalThis", _) => LibraryObject(type.Name),
        ("Provider" or "Providers" or "ProviderKey", _) => IrType.Of(ClassIndex(ProviderClass(type.Name))),
        ("Iterable" or "Iterator" or "AsyncIterable" or "AsyncIterator" or "AsyncIterableIterator", _) => IrType.Object,
        ("AsyncGenerator", _) => AsyncIterator(),
        ("Generator" or "MapIterator" or "SetIterator" or "ArrayIterator" or "StringIterator" or "IterableIterator", _) => Iterator(),
        // spec: TS-ITERATION-007(16). A user iterator can return its
        // own object and can return that same object more than once.
        ("IteratorReturnResult" or "IteratorYieldResult", _) => IrType.Object,
        ("RegExp", _) => RegexClass(false),
        ("RegExpExecArray" or "RegExpMatchArray", _) => RegexClass(true),
        ("RegExpIndicesArray", _) => IndicesClass(),
        ("RegExpStringIterator", _) => Iterator(),
        ("WeakRef", [_]) => WeakReferenceType(),
        ("WeakMap", [var key, var value]) => library.MapOf(WeakKey(type, key),
            SharedEntry(type).HasFlag(TableSlots.Value) ? Any : ContainerItem(TypeOf(value)), weak: true).Type,
        ("WeakSet", [var key]) => library.SetOf(WeakKey(type, key), weak: true).Type,
        ("Date", []) => DateType(),
        // spec: TS-VALUE-011(21). A callback typed as void may return a value.
        // The promise must keep it for await and for the next reaction.
        ("Promise", [var result]) => Promise(TypeOf(result)),
        // spec: CMP-HIL-020(8). Keep the object until resolution reads then.
        ("PromiseLike", [_]) => IrType.Object,
        ("Map" or "ReadonlyMap", [var key, var value]) => MapStorage(key, value, SharedEntry(type)),
        ("Set" or "ReadonlySet", [var item]) => library.SetOf(openSets.Contains(item) || SharedEntry(type).HasFlag(TableSlots.Key) ? Any : TypeOf(item)).Type,
        (var view, _) when ByteKind(view, out var kind) => ByteType(kind),
        (var name, _) when IsError(name) => IrType.Of(ErrorClass(name)),
        _ => throw new NotYetException("a library " + type.Name),
    };

    private Table? TableOf(IrType type) => type is { Kind: IrTypeKind.Constructed, IsNullable: false } && applications[type.Index] is var app
        ? library.CollectionOf(app.Class, app.Arguments) : null;

    private sealed partial class FunctionLowering
    {
        private IrExpression TableCall(Op op)
        {
            var source = Receiver(op.Operands[0]);
            if (MappedHandle(op.Operands[0]) is { } map && op.Name is "entries" or "forEach" or "[Symbol.iterator]")
                source = NativeIteration(map, source);
            var table = owner.TableOf(source.Type) ?? throw new NotYetException("an operation on a collection view");
            return TableMethod(op, source, table, Arguments(op));
        }

        private IrExpression TableMethod(Op op, IrExpression source, Table table, IrExpression[] args)
        {
            var lib = owner.library;
            // spec: TS-PROFILE-023(7). A union owns its entries. Insert
            // both inputs into the result in order, at the wider key type.
            if (op.Name == "union" && !table.IsMap && args is [var right] && right.Type != source.Type &&
                owner.TableOf(right.Type) is { IsMap: false, IsWeak: false } &&
                owner.TableOf(StorageOf(op)) is { IsMap: false, IsWeak: false } result)
            {
                var output = Local("union", result.Type);
                body.Add(Set(output, FilledTable(result, result, source)));
                return FilledTable(result, result, right, output);
            }
            IrExpression Key() => Fit(args.FirstOrDefault() ?? new IrExpression.Null(Any), table.Key);
            return op.Name switch
            {
                // spec: TS-ITERATION-007(11)
                "[Symbol.iterator]" => Cursor(op, source, table.IsMap ? "entries" : "values"),
                "keys" or "values" or "entries" => Cursor(op, source, op.Name),
                "has" => lib.CollectionHas(table, source, Key()),
                "delete" => lib.CollectionDelete(table, source, Key()),
                "clear" => lib.CollectionClear(table, source),
                // spec: TS-COLLECTION-005(1), TS-COLLECTION-005(2)
                "getOrInsert" when args.Length == 2 => lib.MapDefault(table, source, Key(), Fit(args[1], table.Value), null),
                "getOrInsertComputed" when args.Length == 2 => ComputedDefault(table, source, Key(), args[1]),
                "get" => lib.MapGet(table, source, Key(), Presence.OrAbsent),
                "set" when args.Length == 2 => lib.MapSet(table, source, Key(), Fit(args[1], table.Value)),
                "add" => lib.CollectionAdd(table, source, Key()),
                // spec: TS-PROFILE-023(7)
                "union" or "intersection" or "difference" or "symmetricDifference" or
                    "isSubsetOf" or "isSupersetOf" or "isDisjointFrom"
                    when !table.IsMap && args is [var other] && other.Type == source.Type =>
                        lib.SetOperation(table, source, other, op.Name),
                "forEach" when args is [{ Type.Kind: IrTypeKind.Function }, ..] =>
                    lib.CollectionForEach(table, source, EachCallback(table, args[0], args.ElementAtOrDefault(1))),
                _ => throw new NotYetException("a collection " + op.Name),
            };
        }

        // spec: TS-FUNCTION-010(1), VM-EXEC-017(6)
        // The collection supplies its own item and key storage. The same
        // callback may also be called with other members of a union.
        private RuntimeLibrary.Callback EachCallback(Table table, IrExpression callback, IrExpression? thisArg)
        {
            var signature = owner.signatures[callback.Type.Index];
            IrType[] offered = [table.IsMap ? table.Value : table.Key, table.Key, table.Type];
            if (thisArg != null || owner.rest.Contains(callback.Type.Index))
                return ArrayCallback(callback, offered, IrType.Void, thisArg: thisArg);
            if (RuntimeLibrary.Accepts(signature, null, offered)) return new(callback, signature);
            var expected = owner.Signature([.. offered.Take(signature.Parameters.Length)], signature.Result);
            // spec: TS-PATTERN-012(29). The callback can take a
            // different view of each supplied value, including a rest tuple.
            if (!CallableAs(callback.Type, expected)) return ArrayCallback(callback, offered, IrType.Void);
            return new(Fit(callback, expected), owner.signatures[expected.Index]);
        }

        // spec: CMP-HIL-009(7)
        private IrExpression DictionaryLiteral(Op op, Table table)
        {
            var value = Local("dictionary", table.Type);
            body.Add(Set(value, owner.library.CollectionNew(table, true)));
            foreach (var part in op.Parts)
            {
                var key = part.Kind switch
                {
                    PartKind.Member => Text(part.Name!),
                    PartKind.Computed => TextOf(Value(part.Key!)),
                    _ => throw new NotYetException("a dictionary spread"),
                };
                body.Add(Do(owner.library.MapSet(table, Get(value), key, DictionaryItem(part.Value, table.Value))));
            }
            return Get(value);
        }

        // Only a dictionary can lose a key. Every other object has the fields that its type says.
        private void Delete(Op op)
        {
            var source = Receiver(op.Operands[0]);
            if (owner.TableOf(source.Type) is not { IsMap: true } table || table.Key != IrType.String) throw new NotYetException("a deletion from another object");
            body.Add(Do(owner.library.CollectionDelete(table, source, op.Name is { } name ? Text(name) : TextOf(Value(op.Operands[1])))));
            Gives(op, True);
        }

        // spec: CMP-HIL-005(7). Keep the raw lookup in an inferred
        // local until the program has had a chance to test for absence.
        private void KeepMissing(Operand.Temp entry)
        {
            foreach (var use in owner.Consumers(function, entry))
            {
                if (use is not { Kind: OpKind.Store, Variable: { } local } || BindingStorage(local).IsNullable) continue;
                if (local.Kind != VariableKind.Const || local.IsCaptured || IsKept(local) || owner.forward.Contains(local))
                    throw new NotYetException("binding a possibly missing dictionary entry to a required local");
                localValues.Add(entry);
            }
        }

        // spec: CMP-HIL-005(7)
        private void DictionaryAccess(Op op, IrExpression source, Table table, IrExpression key)
        {
            if (!table.IsMap || table.Key != IrType.String) throw new NotYetException("a dictionary with another kind of key");
            if (op.Kind is OpKind.Write or OpKind.WriteAt)
            {
                var item = Fit(Value(op.Operands[^1]), table.Value);
                // An inherited __proto__ setter ignores undefined. An own
                // data property created by a literal or spread shadows it.
                if (op.Operands[^1].TypeOf.May(Kinds.Undefined) && op.Name is null or "__proto__")
                {
                    var receiver = Local("dictionary", source.Type);
                    var name = Local("key", key.Type);
                    var value = Local("item", item.Type);
                    body.Add(Set(receiver, source));
                    body.Add(Set(name, key));
                    body.Add(Set(value, item));
                    var inherited = And(And(Eq(Get(name), Text("__proto__")), Missing(Get(value))),
                        Not(owner.library.CollectionHas(table, Get(receiver), Get(name))));
                    body.Add(IrCode.If(Not(inherited), Do(owner.library.MapSet(table, Get(receiver), Get(name), Get(value)))));
                }
                else body.Add(Do(owner.library.MapSet(table, source, key, item)));
            }
            else
            {
                if (EntryRead(op, source, table, key)) return;
                if (op.Detail == "or absent") KeepMissing(op.Result!);
                if (op.Relies.HasFlag(Relies.KeyPresent))
                    body.Add(IrCode.If(Not(owner.library.CollectionHas(table, source, key)),
                        new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: KeyPresent")));
                // spec: CMP-HIL-005(5,7). An absence test observes
                // the raw lookup, even for a non-null declared member.
                Gives(op, owner.library.MapGet(table, source, key, Presence.OrAbsent),
                    keepStorage: TestedBeforeUse(op.Result!) && (op.Detail == "or absent" || Observed(op)));
            }
        }
    }
}
