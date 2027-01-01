using System.Collections.Immutable;
using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Ordered hash tables (phase-3/29 and phase-3/37). Map<K,V> and Set<K>
// have distinct generic classes, and a dictionary is a Map<string, V>: its keys keep insertion order
// (@caldril-difference TSD-051) and are its own alone (@caldril-difference TSD-052). Both keep a dense array of nullable
// TableEntry<K,V> references; the Set's V is boolean.
//
// The layout, in field order:
//   entries        live keys and values in typed entry objects; null after deletion
//   hashes         each entry's SameValueHash
//   order          each entry's insertion number: strictly increasing along the entries, live
//                  or deleted, and never reused, even across clear()
//   live           whether the entry still holds its key
//   slots          an open-addressed index, twice the entries' capacity: 0 is empty, otherwise
//                  an entry plus one; probing is linear
//   used           the entries written so far, live or deleted
//   size           the live entries
//   next           the next insertion number
//   isDictionary   of a Map only: whether it holds the members of a dictionary, which prints as an object does
// Entries are appended; a deleted one stays, dead, until the next rebuild, which happens when
// the entries are full and compacts the live ones in order into tables sized for twice the
// live count. Lookups are therefore O(1) expected, and insertion amortized O(1).
//
// A map a host built (native_values::mapAdd in the VM) has entries and an empty `slots`: Lookup
// rebuilds it, which hashes its keys and indexes it.
//
// The rules:
// - keys compare as `===` does (IrExpression.Binary Equal on the key carrier, so whatever the
//   carrier), except that NaN equals NaN: SameKey;
// - a key of -0 is held as 0, so no key read back is -0: NormalKey (03-profile.html section 6);
// - an entry keeps the key it was created with; setting an equal key replaces the value only;
// - iteration (Advance) visits entries in insertion order and reads the table as it goes: it
//   remembers the insertion number it last visited, so an entry added during the iteration is
//   visited, one deleted before it is reached is not, a key deleted and set again is a new
//   entry, and a rebuild or clear() under it moves nothing it has still to visit.
public sealed partial class RuntimeLibrary
{
    // Bind the required field layout to a class of the linked runtime library.
    public Func<IrClass, int>? DefineClass { get; init; }

    private const int EntriesField = 0;
    private const int HashesField = 1;
    private const int OrderField = 2;
    private const int LiveField = 3;
    private const int SlotsField = 4;
    private const int UsedField = 5;
    private const int SizeField = 6;
    private const int NextField = 7;
    // Whether a map is a dictionary.
    public const int IsDictionaryField = 8;

    // The entries' first capacity, and the slots'.
    private const double FirstCapacity = 8;

    public Func<int, ImmutableArray<IrType>, IrType> ConstructType { private get; init; } = null!;
    public Func<IrType, bool> ContainsParameter { private get; init; } = IsOpen;

    private int? entryClass, mapClass, setClass, weakMapClass, weakSetClass;

    public sealed record Collection(bool IsMap, int Class, IrType Type, IrType Key, IrType Value, IrType Entry, bool IsWeak = false)
    {
        internal IrType Entries => IrType.ArrayOf(Entry.OrNull());
        public string Name => IsWeak ? (IsMap ? "WeakMap" : "WeakSet") : (IsMap ? "Map" : "Set");
    }

    public Collection MapOf(IrType key, IrType value, bool weak = false) => MakeCollection(true, key, value, weak);
    public Collection SetOf(IrType key, bool weak = false) => MakeCollection(false, key, IrType.Boolean, weak);

    public Collection? CollectionOf(int layout, ImmutableArray<IrType> arguments) =>
        layout == mapClass ? MapOf(arguments[0], arguments[1]) :
        layout == setClass ? SetOf(arguments[0]) :
        layout == weakMapClass ? MapOf(arguments[0], arguments[1], weak: true) :
        layout == weakSetClass ? SetOf(arguments[0], weak: true) : null;

    // spec: CMP-HIL-016(1)
    private Collection MakeCollection(bool isMap, IrType key, IrType value, bool weak)
    {
        var define = DefineClass ?? throw new InvalidOperationException("The program defines no collection classes.");
        if (weak)
        {
            ref var weakLayout = ref (isMap ? ref weakMapClass : ref weakSetClass);
            weakLayout ??= define(new IrClass(isMap ? "WeakMap" : "WeakSet", null, [new IrField("table", IrType.Object)], [])
                { TypeParameterCount = isMap ? 2 : 1 });
            return new Collection(isMap, weakLayout.Value, ConstructType(weakLayout.Value, isMap ? [key, value] : [key]),
                key, value, default, IsWeak: true);
        }
        var k = IrType.ClassParameter(0);
        var v = IrType.ClassParameter(1);
        entryClass ??= define(new IrClass("TableEntry", null, [new IrField("key", k), new IrField("value", v)], [])
            { TypeParameterCount = 2 });
        ref var layout = ref (isMap ? ref mapClass : ref setClass);
        if (layout is null)
        {
            var entry = ConstructType(entryClass.Value, [k, isMap ? v : IrType.Boolean]);
            ImmutableArray<IrField> fields = [
                new IrField("entries", IrType.ArrayOf(entry.OrNull())),
                new IrField("hashes", IrType.ArrayOf(IrType.Number)),
                new IrField("order", IrType.ArrayOf(IrType.Number)),
                new IrField("live", IrType.ArrayOf(IrType.Boolean)),
                new IrField("slots", IrType.ArrayOf(IrType.Number)),
                new IrField("used", IrType.Number),
                new IrField("size", IrType.Number),
                new IrField("next", IrType.Number),
            ];
            layout = define(new IrClass(isMap ? "Map" : "Set", null, isMap ? fields.Add(new IrField("isDictionary", IrType.Boolean)) : fields, []) { TypeParameterCount = isMap ? 2 : 1 });
        }
        return new Collection(isMap, layout.Value, ConstructType(layout.Value, isMap ? [key, value] : [key]), key, value,
            ConstructType(entryClass.Value, [key, value]));
    }

    private IrExpression TableCall(Collection collection, string name, IrType result, IrExpression[] arguments,
        Func<IrFunctionBuilder, Collection, IEnumerable<IrStatement>> definition)
    {
        if (ContainsParameter(collection.Type) || ContainsParameter(result) || arguments.Any(argument => ContainsParameter(argument.Type)))
            throw new ArgumentException($"{name} has an unbound type parameter.", nameof(collection));
        return Invoke(name, result, arguments, f => definition(f, collection));
    }

    // ---- reads the program's lowering makes inline ---------------------------------

    // The field `size` reads.
    public static int CollectionSizeField => SizeField;

    // size
    public static IrExpression CollectionSize(Collection c, IrExpression collection) =>
        new IrExpression.GetField(collection, SizeField, IrType.Number);

    // Whether a Map's storage was made for a dictionary.
    public static IrExpression IsDictionary(IrExpression map) => Field(map, IsDictionaryField, IrType.Boolean);

    // The key, value and insertion number of a live entry.
    public static IrExpression CollectionKeyAt(Collection c, IrExpression collection, IrExpression entry) =>
        Field(EntryAt(c, collection, entry), 0, c.Key);

    public static IrExpression CollectionValueAt(Collection c, IrExpression collection, IrExpression entry) =>
        Field(EntryAt(c, collection, entry), 1, c.Value);

    private static IrExpression.Narrow EntryAt(Collection c, IrExpression collection, IrExpression entry) =>
        new IrExpression.Narrow(IrCode.At(Field(collection, EntriesField, c.Entries), entry), c.Entry);

    public static IrExpression CollectionOrderAt(IrExpression collection, IrExpression entry) =>
        IrCode.At(Field(collection, OrderField, IrType.ArrayOf(IrType.Number)), entry);

    // ---- construction ---------------------------------------------------------------

    // new Map(), new Set(), {}: empty. A dictionary has the storage of a Map with string keys, so the object says which it is.
    public IrExpression CollectionNew(Collection c, bool isDictionary = false) =>
        TableCall(c, CollectionName(c, isDictionary ? "createDictionary" : "create"), c.Type, [], (f, c) =>
        [
            Return(new IrExpression.NewGeneric(c.Type, null, c.IsWeak
                ? [WeakTable("create", IrType.Object)]
                : [
                .. EmptyTables(c),
                Num(0),
                Num(0),
                Num(0),
                .. c.IsMap ? [new IrExpression.Boolean(isDictionary)] : Array.Empty<IrExpression>(),
                ])),
        ]);

    // new Set(array): the elements added in order.
    public IrExpression SetFromArray(Collection c, IrExpression array)
    {
        if (c.IsMap || array.Type != IrType.ArrayOf(c.Key))
            throw new ArgumentException($"A Set of {Describe(c.Key)} is not made from {Describe(array.Type)}.", nameof(array));
        return TableCall(c, CollectionName(c, "fromArray"), c.Type, [array], (f, c) =>
        {
            var a = f.Parameter("a", IrType.ArrayOf(c.Key));
            var set = f.Local("set", c.Type);
            var index = f.Local("index", IrType.Number);
            return
            [
                Set(set, CollectionNew(c)),
                Set(index, Num(0)),
                While(Lt(Get(index), Length(Get(a))),
                    Do(CollectionAdd(c, Get(set), IrCode.At(Get(a), Get(index)))),
                    Set(index, Add(Get(index), Num(1)))),
                Return(Get(set)),
            ];
        });
    }

    // new Map(map), new Set(set): a new collection of the same entries, in the same order.
    public IrExpression CollectionCopy(Collection c, IrExpression source, bool asCollection = false)
    {
        RequireCollection(c, source);
        return TableCall(c, CollectionName(c, asCollection ? "from" : "copy"), c.Type, [source], (f, c) =>
        {
            var from = f.Parameter("from", c.Type);
            var copy = f.Local("copy", c.Type);
            var entry = f.Local("entry", IrType.Number);
            return
            [
                Set(copy, CollectionNew(c)),
                .. c.IsMap && !asCollection ? [SetField(Get(copy), IsDictionaryField, Field(Get(from), IsDictionaryField, IrType.Boolean))] : Array.Empty<IrStatement>(),
                Set(entry, Num(0)),
                While(Lt(Get(entry), Used(Get(from))),
                    If(LiveAt(Get(from), Get(entry)),
                        Do(Insert(c, Get(copy), CollectionKeyAt(c, Get(from), Get(entry)), CollectionValueAt(c, Get(from), Get(entry))))),
                    Set(entry, Add(Get(entry), Num(1)))),
                Return(Get(copy)),
            ];
        });
    }

    // ---- the methods ----------------------------------------------------------------

    // map.set(key, value): the map.
    public IrExpression MapSet(Collection c, IrExpression map, IrExpression key, IrExpression value)
    {
        if (!c.IsMap)
            throw new ArgumentException("set is a Map's method.", nameof(c));
        return Insert(c, map, key, value);
    }

    // set.add(value): the set.
    public IrExpression CollectionAdd(Collection c, IrExpression set, IrExpression value)
    {
        if (c.IsMap)
            throw new ArgumentException("add is a Set's method.", nameof(c));
        return Insert(c, set, value, True);
    }

    // The message of the trap for a read of a key a dictionary does not have.
    // @caldril-difference TSD-050
    public const string MissingKeyMessage =
        "the dictionary has no entry for this key, and its value type does not include undefined: test the key first with Object.hasOwn(dictionary, key), or declare the value type as T | undefined";

    // map.get(key): the value, or the absent value, in the carrier of `V | undefined`. A
    // dictionary's read is the same lookup, and traps on a miss when its value type has no
    // undefined (PresenceMiss.Trap): the result is then V itself.
    public IrExpression MapGet(Collection c, IrExpression map, IrExpression key, Presence presence)
    {
        if (!c.IsMap)
            throw new ArgumentException("get is a Map's method.", nameof(c));
        var traps = presence.Miss == PresenceMiss.Trap;
        if (traps && c.IsWeak)
            throw new ArgumentException("A weak table's get gives the absent value for a missing key.", nameof(presence));
        var result = presence.Carrier(c.Value);
        RequireKey(c, map, key);
        if (c.IsWeak)
            return WeakGet(map, key, result);
        return TableCall(c, CollectionName(c, traps ? "read" : "get"), result, [map, key], (f, c) =>
        {
            var m = f.Parameter("map", c.Type);
            var k = f.Parameter("key", c.Key);
            var entry = f.Local("entry", IrType.Number);
            return
            [
                .. Lookup(f, c, m, k, KeyHash(Get(k)), entry),
                If(Lt(Get(entry), Num(0)), traps
                    ? new IrStatement.Trap(Caldril.Bytecode.TrapCode.NullDeref, MissingKeyMessage)
                    : Return(presence.Missing(result))),
                Return(Presence.Found(CollectionValueAt(c, Get(m), Get(entry)), result)),
            ];
        });
    }

    public IrExpression MapDefault(Collection c, IrExpression map, IrExpression key, IrExpression argument, Callback? callback) =>
        TableCall(c, Name(callback.HasValue ? $"{c.Name}.getOrInsertComputed" : $"{c.Name}.getOrInsert", c.Type, argument.Type),
            c.Value, [map, key, argument], (f, c) =>
        {
            var m = f.Parameter("map", c.Type);
            var k = f.Parameter("key", c.Key);
            var supplied = f.Parameter("default", argument.Type);
            var entry = f.Local("entry", IrType.Number);
            var value = f.Local("value", c.Value);
            IrExpression fallback = Get(supplied);
            if (callback is { } cb)
                fallback = CallBack(supplied, cb, c.IsWeak ? Get(k) : NormalKey(k));
            if (c.IsWeak)
                return [
                    If(WeakLookup("has", Get(m), Get(k)), Return(WeakGet(Get(m), Get(k), c.Value))),
                    Set(value, fallback), Do(MapSet(c, Get(m), Get(k), Get(value))), Return(Get(value)),
                ];
            return [
                .. Lookup(f, c, m, k, KeyHash(Get(k)), entry),
                If(Ge(Get(entry), Num(0)), Return(CollectionValueAt(c, Get(m), Get(entry)))),
                Set(value, fallback), Do(MapSet(c, Get(m), Get(k), Get(value))), Return(Get(value)),
            ];
        });

    public IrExpression SetOperation(Collection c, IrExpression receiver, IrExpression other, string operation)
    {
        var predicate = operation is "isSubsetOf" or "isSupersetOf" or "isDisjointFrom";
        return TableCall(c, CollectionName(c, operation), predicate ? IrType.Boolean : c.Type,
            [receiver, other], (f, c) =>
        {
            var left = f.Parameter("left", c.Type);
            var right = f.Parameter("right", c.Type);
            var index = f.Local("entry", IrType.Number);
            var result = predicate ? null : f.Local("result", c.Type);
            var body = new List<IrStatement>();
            if (result is not null) body.Add(Set(result, CollectionNew(c)));

            void Walk(IrLocal source, IrLocal operand, bool second)
            {
                var key = CollectionKeyAt(c, Get(source), Get(index));
                var present = CollectionHas(c, Get(operand), key);
                var action = predicate
                    ? If(operation == "isDisjointFrom" ? present : Not(present), Return(False))
                    : Do(CollectionAdd(c, Get(result!), key));
                if (!predicate && (operation != "union" || second))
                    action = If(operation == "intersection" ? present : Not(present), action);
                body.Add(Set(index, Num(0)));
                body.Add(While(Lt(Get(index), Used(Get(source))), If(LiveAt(Get(source), Get(index)), action),
                    Set(index, Add(Get(index), Num(1)))));
            }

            if (operation == "isSupersetOf") Walk(right, left, false);
            else if (operation == "intersection")
            {
                // JavaScript walks the smaller set, the receiver when they are as large: its order is the result's.
                var walked = f.Local("walked", c.Type);
                var tested = f.Local("tested", c.Type);
                body.AddRange([
                    Set(walked, Get(left)), Set(tested, Get(right)),
                    If(Gt(CollectionSize(c, Get(left)), CollectionSize(c, Get(right))),
                        Set(walked, Get(right)), Set(tested, Get(left))),
                ]);
                Walk(walked, tested, false);
            }
            else Walk(left, right, false);
            if (operation is "union" or "symmetricDifference") Walk(right, left, true);
            body.Add(Return(predicate ? True : Get(result!)));
            return body;
        });
    }

    // map.has(key), set.has(value)
    public IrExpression CollectionHas(Collection c, IrExpression collection, IrExpression key)
    {
        RequireKey(c, collection, key);
        if (c.IsWeak)
            return WeakLookup("has", collection, key);
        return TableCall(c, CollectionName(c, "has"), IrType.Boolean, [collection, key], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var k = f.Parameter("key", c.Key);
            var entry = f.Local("entry", IrType.Number);
            return [.. Lookup(f, c, m, k, KeyHash(Get(k)), entry), Return(Ge(Get(entry), Num(0)))];
        });
    }

    // map.delete(key), set.delete(value): whether it was present. The entry stays, dead, until
    // the next rebuild, with its references cleared.
    public IrExpression CollectionDelete(Collection c, IrExpression collection, IrExpression key)
    {
        RequireKey(c, collection, key);
        if (c.IsWeak)
            return WeakLookup("remove", collection, key);
        return TableCall(c, CollectionName(c, "delete"), IrType.Boolean, [collection, key], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var k = f.Parameter("key", c.Key);
            var entry = f.Local("entry", IrType.Number);
            var statements = new List<IrStatement>(Lookup(f, c, m, k, KeyHash(Get(k)), entry))
            {
                If(Lt(Get(entry), Num(0)), Return(False)),
                Store(Field(Get(m), LiveField, IrType.ArrayOf(IrType.Boolean)), Get(entry), False),
            };
            statements.Add(Store(Field(Get(m), EntriesField, c.Entries), Get(entry), new IrExpression.Null(c.Entry.OrNull())));
            statements.Add(SetField(Get(m), SizeField, Sub(CollectionSize(c, Get(m)), Num(1))));
            statements.Add(Return(True));
            return statements;
        });
    }

    // clear(): new, empty tables. The insertion numbers go on, so an iteration under way visits
    // only what is added after.
    public IrExpression CollectionClear(Collection c, IrExpression collection)
    {
        RequireCollection(c, collection);
        return TableCall(c, CollectionName(c, "clear"), IrType.Void, [collection], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var tables = EmptyTables(c);
            var statements = new List<IrStatement>();
            for (var field = 0; field < tables.Length; field++)
                statements.Add(SetField(Get(m), field, tables[field]));
            statements.Add(SetField(Get(m), UsedField, Num(0)));
            statements.Add(SetField(Get(m), SizeField, Num(0)));
            statements.Add(new IrStatement.Return(null));
            return statements;
        });
    }

    // Read the live length but save each item before the selector can mutate the array.
    // Both tables preserve first-key order and the order of items within a group.
    public IrExpression GroupBy(Collection table, IrExpression items, Callback selector, bool dictionary,
        Func<IrExpression, IrType, IrExpression> convert) =>
        TableCall(table, Name(dictionary ? "Object.groupBy" : "Map.groupBy", table.Type, items.Type, selector.Function.Type),
            table.Type, [items, selector.Function], (f, c) =>
        {
            // Object keys are text. Map keys keep their original type.
            var numeric = dictionary && selector.Signature.Result == IrType.Number;
            var callback = numeric ? selector : selector with { Signature = new IrFunctionType(selector.Signature.Parameters, c.Key) };
            var source = f.Parameter("items", items.Type);
            var fn = f.Parameter("selector", selector.Function.Type);
            var groups = f.Local("groups", c.Type);
            var index = f.Local("index", IrType.Number);
            var array = c.Value.NonNull();
            var item = f.Local("item", array.ElementType());
            var key = f.Local("key", c.Key);
            var bucket = f.Local("bucket", array.OrNull());
            var single = new IrExpression.ArrayLiteral(array, [Get(item)]);
            var selected = CallBack(fn, callback, Get(item), Get(index));
            return [
                Set(groups, CollectionNew(c, dictionary)),
                Set(index, Num(0)),
                While(Lt(Get(index), Length(Get(source))),
                    Set(item, convert(IrCode.At(Get(source), Get(index)), item.Type)),
                    Set(key, numeric ? NumberText(selected) : selected),
                    Set(bucket, MapGet(c, Get(groups), Get(key), Presence.OrAbsent)),
                    IfElse(new IrExpression.IsNull(Get(bucket)),
                        [Do(MapSet(c, Get(groups), Get(key), Presence.Found(single, c.Value)))],
                        [Do(new IrExpression.ArrayAppend(new IrExpression.Narrow(Get(bucket), array), single))]),
                    Set(index, Add(Get(index), Num(1)))),
                Return(Get(groups)),
            ];
        });

    // map.forEach(f) with (value, key, map), set.forEach(f) with (value, value, set), or fewer:
    // an iteration by Advance, so the callback may change the collection.
    public IrExpression CollectionForEach(Collection c, IrExpression collection, Callback callback)
    {
        RequireCollection(c, collection);
        if (callback.Function.Type.Kind != IrTypeKind.Function)
            throw new ArgumentException("A callback is a function value.", nameof(callback));
        var offered = c.IsMap ? new[] { c.Value, c.Key, c.Type } : new[] { c.Key, c.Key, c.Type };
        if (!Accepts(callback.Signature, callback.Widens, offered))
            throw new ArgumentException("The callback does not take what forEach passes.", nameof(callback));
        return TableCall(c, Name(CollectionKind(c) + ".forEach", c.Type, callback.Function.Type), IrType.Void, [collection, callback.Function], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var function = f.Parameter("callback", callback.Function.Type);
            var index = f.Local("index", IrType.Number);
            var last = f.Local("last", IrType.Number);
            var entry = f.Local("entry", IrType.Number);
            var key = CollectionKeyAt(c, Get(m), Get(entry));
            var call = c.IsMap
                ? CallBack(function, callback, CollectionValueAt(c, Get(m), Get(entry)), key, Get(m))
                : CallBack(function, callback, key, key, Get(m));
            return
            [
                Set(index, Num(0)),
                Set(last, Num(-1)),
                While(True,
                    Set(entry, CollectionAdvance(c, Get(m), Get(index), Get(last))),
                    If(Lt(Get(entry), Num(0)), Break),
                    Set(last, CollectionOrderAt(Get(m), Get(entry))),
                    Set(index, Add(Get(entry), Num(1))),
                    Do(call)),
                new IrStatement.Return(null),
            ];
        });
    }

    // The entry an iteration visits next, or -1 when it has visited them all. `index` is one past
    // the entry it visited last (0 at the start), and `last` that entry's insertion number (-1 at
    // the start). A rebuild or clear() may have moved the entries down since: the walk back finds
    // the first entry inserted after `last`, since insertion numbers increase along the entries.
    // spec: CMP-HIL-016(5)
    public IrExpression CollectionAdvance(Collection c, IrExpression collection, IrExpression index, IrExpression last)
    {
        RequireCollection(c, collection);
        return TableCall(c, CollectionName(c, "advance"), IrType.Number, [collection, index, last], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var from = f.Parameter("index", IrType.Number);
            var after = f.Parameter("last", IrType.Number);
            var used = f.Local("used", IrType.Number);
            var order = f.Local("order", IrType.ArrayOf(IrType.Number));
            var live = f.Local("live", IrType.ArrayOf(IrType.Boolean));
            return
            [
                Set(used, Used(Get(m))),
                Set(order, Field(Get(m), OrderField, IrType.ArrayOf(IrType.Number))),
                Set(live, Field(Get(m), LiveField, IrType.ArrayOf(IrType.Boolean))),
                If(Gt(Get(from), Get(used)), Set(from, Get(used))),
                While(And(Gt(Get(from), Num(0)), Gt(IrCode.At(Get(order), Sub(Get(from), Num(1))), Get(after))),
                    Set(from, Sub(Get(from), Num(1)))),
                While(Lt(Get(from), Get(used)),
                    If(And(IrCode.At(Get(live), Get(from)), Gt(IrCode.At(Get(order), Get(from)), Get(after))), Return(Get(from))),
                    Set(from, Add(Get(from), Num(1)))),
                Return(Num(-1)),
            ];
        });
    }

    // [...map.keys()], [...set], new Set(map.keys()): the keys, in order, as a new array.
    public IrExpression CollectionKeys(Collection c, IrExpression collection,
        IrType? destination = null, Func<IrExpression, IrType, IrExpression>? store = null) =>
        Entries(c, collection, keys: true, destination, store);

    // [...map.values()]: the values, in order, as a new array.
    public IrExpression MapValues(Collection c, IrExpression map,
        IrType? destination = null, Func<IrExpression, IrType, IrExpression>? store = null)
    {
        if (!c.IsMap)
            throw new ArgumentException("A Set's values are its keys.", nameof(c));
        return Entries(c, map, keys: false, destination, store);
    }

    private IrExpression Entries(Collection c, IrExpression collection, bool keys,
        IrType? destination, Func<IrExpression, IrType, IrExpression>? store)
    {
        RequireCollection(c, collection);
        var element = keys ? c.Key : c.Value;
        var arrayType = destination ?? IrType.ArrayOf(element);
        var name = keys ? "keys" : "values";
        return TableCall(c, destination is null ? CollectionName(c, name) : Name(name, c.Type, arrayType), arrayType, [collection], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var result = f.Local("result", arrayType);
            var entry = f.Local("entry", IrType.Number);
            var read = keys ? CollectionKeyAt(c, Get(m), Get(entry)) : CollectionValueAt(c, Get(m), Get(entry));
            var item = store?.Invoke(read, arrayType.ElementType()) ?? read;
            return
            [
                Set(result, new IrExpression.ArrayLiteral(arrayType, [])),
                Set(entry, Num(0)),
                While(Lt(Get(entry), Used(Get(m))),
                    If(LiveAt(Get(m), Get(entry)), Do(new IrExpression.ArrayAppend(Get(result), new IrExpression.ArrayLiteral(arrayType, [item])))),
                    Set(entry, Add(Get(entry), Num(1)))),
                Return(Get(result)),
            ];
        });
    }

    // Copy live entries in insertion order. The outer array and every pair are fresh.
    public IrExpression MapEntries(Collection c, IrExpression map, IrType pair,
        IrType? destination = null, Func<IrExpression, IrType, IrExpression>? store = null)
    {
        RequireCollection(c, map);
        var resultType = destination ?? IrType.ArrayOf(pair);
        return TableCall(c, Name("Map.entries", c.Type, pair, resultType), resultType, [map], (f, c) =>
        {
            var source = f.Parameter("map", c.Type);
            var result = f.Local("result", resultType);
            var entry = f.Local("entry", IrType.Number);
            var key = CollectionKeyAt(c, Get(source), Get(entry));
            var value = CollectionValueAt(c, Get(source), Get(entry));
            var tuple = EntryPair(pair, key, c.IsMap ? value : key);
            var item = store?.Invoke(tuple, resultType.ElementType()) ?? tuple;
            return [
                Set(result, new IrExpression.ArrayLiteral(resultType, [])),
                Set(entry, Num(0)),
                While(Lt(Get(entry), Used(Get(source))),
                    If(LiveAt(Get(source), Get(entry)),
                        Do(new IrExpression.ArrayAppend(Get(result), new IrExpression.ArrayLiteral(resultType, [item])))),
                    Set(entry, Add(Get(entry), Num(1)))),
                Return(Get(result)),
            ];
        });
    }

    public static IrExpression EntryPair(IrType pair, IrExpression key, IrExpression value) =>
        new IrExpression.ArrayLiteral(pair, [PairSlot(key, pair.ElementType()), PairSlot(value, pair.ElementType())]);

    public IrExpression CollectionProject(Collection c, IrExpression collection, Callback callback, string members, IrType? pair = null)
    {
        var output = IrType.ArrayOf(callback.Signature.Result);
        return TableCall(c, Name("Array.from." + members, c.Type, callback.Function.Type), output, [collection, callback.Function], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var fn = f.Parameter("mapper", callback.Function.Type);
            var result = f.Local("result", output);
            var entry = f.Local("entry", IrType.Number);
            var next = f.Local("next", IrType.Number);
            var last = f.Local("last", IrType.Number);
            var key = CollectionKeyAt(c, Get(m), Get(entry));
            var position = Length(Get(result));
            var call = members switch
            {
                "entries" => CallBack(fn, callback, EntryPair(pair!.Value, key,
                    c.IsMap ? CollectionValueAt(c, Get(m), Get(entry)) : key), position),
                "values" => CallBack(fn, callback, CollectionValueAt(c, Get(m), Get(entry)), position),
                _ => CallBack(fn, callback, key, position),
            };
            return [
                Set(result, new IrExpression.ArrayLiteral(output, [])), Set(next, Num(0)), Set(last, Num(-1)),
                While(True, Set(entry, CollectionAdvance(c, Get(m), Get(next), Get(last))),
                    If(Lt(Get(entry), Num(0)), Break),
                    Set(last, CollectionOrderAt(Get(m), Get(entry))), Set(next, Add(Get(entry), Num(1))),
                    Do(new IrExpression.ArrayAppend(Get(result), new IrExpression.ArrayLiteral(output, [call])))),
                Return(Get(result)),
            ];
        });
    }

    // ---- the table --------------------------------------------------------------------

    // Sets key to value: an existing key keeps its entry and its key, and takes the value; a new
    // one is appended, after a rebuild when the entries are full. The collection is the result.
    // spec: CMP-HIL-016(3)
    private IrExpression Insert(Collection c, IrExpression collection, IrExpression key, IrExpression value)
    {
        RequireKey(c, collection, key);
        if (value.Type != c.Value)
            throw new ArgumentException($"A value of {Describe(c.Type)} is {Describe(c.Value)}, not {Describe(value.Type)}.", nameof(value));
        if (c.IsWeak)
            return WeakInsert(c, collection, key, value);
        return TableCall(c, CollectionName(c, "insert"), c.Type, [collection, key, value], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var k = f.Parameter("key", c.Key);
            var v = f.Parameter("value", c.Value);
            var hash = f.Local("hash", IrType.Number);
            var entry = f.Local("entry", IrType.Number);
            var entries = Field(Get(m), EntriesField, c.Entries);
            return
            [
                Set(hash, KeyHash(Get(k))),
                .. Lookup(f, c, m, k, Get(hash), entry),
                If(Ge(Get(entry), Num(0)),
                    SetField(EntryAt(c, Get(m), Get(entry)), 1, Get(v)),
                    Return(Get(m))),
                If(Eq(Used(Get(m)), Length(entries)),
                    Do(Rebuild(c, Get(m), Add(CollectionSize(c, Get(m)), Num(1))))),
                Set(entry, Used(Get(m))),
                Store(entries, Get(entry), new IrExpression.Inject(new IrExpression.NewGeneric(c.Entry, null, [NormalKey(k), Get(v)]), c.Entry.OrNull())),
                Store(Field(Get(m), HashesField, IrType.ArrayOf(IrType.Number)), Get(entry), Get(hash)),
                Store(Field(Get(m), OrderField, IrType.ArrayOf(IrType.Number)), Get(entry), Field(Get(m), NextField, IrType.Number)),
                Store(Field(Get(m), LiveField, IrType.ArrayOf(IrType.Boolean)), Get(entry), True),
                SetField(Get(m), NextField, Add(Field(Get(m), NextField, IrType.Number), Num(1))),
                SetField(Get(m), UsedField, Add(Get(entry), Num(1))),
                SetField(Get(m), SizeField, Add(CollectionSize(c, Get(m)), Num(1))),
                .. Place(f, m, entry, Get(hash)),
                Return(Get(m)),
            ];
        });
    }

    // Sets `entry` to the live entry whose key is the same as `key`, or -1: the probe, written into
    // each method that looks a key up rather than called, since a call is the costly part of it.
    private IEnumerable<IrStatement> Lookup(IrFunctionBuilder f, Collection c, IrLocal m, IrLocal key, IrExpression hash, IrLocal entry)
    {
        var h = f.Local("hash", IrType.Number);
        var slots = f.Local("slots", IrType.ArrayOf(IrType.Number));
        var hashes = f.Local("hashes", IrType.ArrayOf(IrType.Number));
        var live = f.Local("live", IrType.ArrayOf(IrType.Boolean));
        var slot = f.Local("slot", IrType.Number);
        var stored = f.Local("stored", IrType.Number);
        var candidate = f.Local("candidate", c.Key);
        return
        [
            If(Eq(Length(Field(Get(m), SlotsField, IrType.ArrayOf(IrType.Number))), Num(0)), Do(Rebuild(c, Get(m), CollectionSize(c, Get(m))))),
            Set(h, hash),
            Set(slots, Field(Get(m), SlotsField, IrType.ArrayOf(IrType.Number))),
            Set(hashes, Field(Get(m), HashesField, IrType.ArrayOf(IrType.Number))),
            Set(live, Field(Get(m), LiveField, IrType.ArrayOf(IrType.Boolean))),
            Set(entry, Num(-1)),
            .. FirstSlot(slot, Get(h), slots),
            While(True,
            [
                Set(stored, IrCode.At(Get(slots), Get(slot))),
                If(Eq(Get(stored), Num(0)), Break),
                Set(stored, Sub(Get(stored), Num(1))),
                If(And(IrCode.At(Get(live), Get(stored)), Eq(IrCode.At(Get(hashes), Get(stored)), Get(h))),
                    Set(candidate, CollectionKeyAt(c, Get(m), Get(stored))),
                    If(SameKey(candidate, key), Set(entry, Get(stored)), Break)),
                .. NextSlot(slot, slots),
            ]),
        ];
    }

    // Records the entry, whose hash is `hash`, in the first free slot from its hash's.
    private static IEnumerable<IrStatement> Place(IrFunctionBuilder f, IrLocal m, IrLocal entry, IrExpression hash)
    {
        var slots = f.Local("placeSlots", IrType.ArrayOf(IrType.Number));
        var slot = f.Local("placeSlot", IrType.Number);
        return
        [
            Set(slots, Field(Get(m), SlotsField, IrType.ArrayOf(IrType.Number))),
            .. FirstSlot(slot, hash, slots),
            While(Ne(IrCode.At(Get(slots), Get(slot)), Num(0)), NextSlot(slot, slots)),
            Store(Get(slots), Get(slot), Add(Get(entry), Num(1))),
        ];
    }

    // Compacts the live entries, in order, into tables of at least twice `needed` entries, and
    // indexes them again. Insertion numbers move with their entries. The hashes are computed for a
    // map that was not indexed.
    private IrExpression Rebuild(Collection c, IrExpression collection, IrExpression needed) =>
        TableCall(c, CollectionName(c, "rebuild"), IrType.Void, [collection, needed], (f, c) =>
        {
            var m = f.Parameter("collection", c.Type);
            var wanted = f.Parameter("needed", IrType.Number);
            var capacity = f.Local("capacity", IrType.Number);
            var tables = new[]
            {
                (Field: EntriesField, Type: c.Entries),
                (Field: HashesField, Type: IrType.ArrayOf(IrType.Number)),
                (Field: OrderField, Type: IrType.ArrayOf(IrType.Number)),
                (Field: LiveField, Type: IrType.ArrayOf(IrType.Boolean)),
            };
            var old = tables.Select(table => f.Local("old" + table.Field, table.Type)).ToArray();
            var fresh = tables.Select(table => f.Local("new" + table.Field, table.Type)).ToArray();
            var at = f.Local("at", IrType.Number);
            var kept = f.Local("kept", IrType.Number);
            var indexed = f.Local("indexed", IrType.Boolean);
            var key = f.Local("key", c.Key);
            var statements = new List<IrStatement>
            {
                Set(indexed, Ne(Length(Field(Get(m), SlotsField, IrType.ArrayOf(IrType.Number))), Num(0))),
                Set(capacity, Num(FirstCapacity)),
                While(Lt(Get(capacity), Mul(Get(wanted), Num(2))), Set(capacity, Mul(Get(capacity), Num(2)))),
            };
            for (var index = 0; index < tables.Length; index++)
            {
                statements.Add(Set(old[index], Field(Get(m), tables[index].Field, tables[index].Type)));
                statements.Add(Set(fresh[index], new IrExpression.NewArray(tables[index].Type, Get(capacity), Fill(tables[index].Type.ElementType()))));
            }
            statements.Add(Set(at, Num(0)));
            statements.Add(Set(kept, Num(0)));
            statements.Add(While(Lt(Get(at), Used(Get(m))),
                If(IrCode.At(Get(old[LiveField]), Get(at)),
                    [.. Enumerable.Range(0, tables.Length).Select(index => Store(Get(fresh[index]), Get(kept), IrCode.At(Get(old[index]), Get(at)))),
                     If(Not(Get(indexed)),
                         Set(key, CollectionKeyAt(c, Get(m), Get(at))),
                         Store(Get(fresh[HashesField]), Get(kept), KeyHash(Get(key)))),
                     Set(kept, Add(Get(kept), Num(1)))]),
                Set(at, Add(Get(at), Num(1)))));
            for (var index = 0; index < tables.Length; index++)
                statements.Add(SetField(Get(m), tables[index].Field, Get(fresh[index])));
            statements.Add(SetField(Get(m), UsedField, Get(kept)));
            statements.Add(SetField(Get(m), SlotsField, new IrExpression.NewArray(IrType.ArrayOf(IrType.Number), Mul(Get(capacity), Num(2)), Num(0))));
            statements.Add(Set(at, Num(0)));
            statements.Add(While(Lt(Get(at), Get(kept)),
            [
                .. Place(f, m, at, IrCode.At(Get(fresh[HashesField]), Get(at))),
                Set(at, Add(Get(at), Num(1))),
            ]));
            statements.Add(new IrStatement.Return(null));
            return statements;
        });

    // `===` on the key carrier, with NaN the same as NaN:
    // a number key directly, a number boxed in an Object carrier through its runtime test.
    // spec: CMP-HIL-016(2)
    private static IrExpression SameKey(IrLocal stored, IrLocal key)
    {
        if (key.Type.IsTypeParameter)
        {
            var left = BoxKey(Get(stored));
            var right = BoxKey(Get(key));
            return Or(Eq(left, right), And(BoxedNaN(left), BoxedNaN(right)));
        }
        var same = Eq(Get(stored), Get(key));
        return key.Type.Kind switch
        {
            IrTypeKind.Number => Or(same, And(IsNaN(Get(stored)), IsNaN(Get(key)))),
            IrTypeKind.Object => Or(same, And(BoxedNaN(Get(stored)), BoxedNaN(Get(key)))),
            _ => same,
        };

        static IrExpression IsNaN(IrExpression value) => Ne(value, value);

        static IrExpression BoxedNaN(IrExpression value) =>
            And(new IrExpression.HasType(value, IrType.Number),
                IsNaN(new IrExpression.Narrow(value, IrType.Number)));
    }

    // The key a new entry holds: JavaScript's collections turn a key of -0 into 0
    // (03-profile.html section 6). The two are one key already, so a lookup needs no change.
    private static IrExpression NormalKey(IrLocal key)
    {
        if (key.Type.Kind == IrTypeKind.Number)
            return Cond(Eq(Get(key), Num(0)), Num(0), Get(key));
        if (!key.Type.IsTypeParameter && key.Type.Kind != IrTypeKind.Object)
            return Get(key);
        IrExpression boxed = key.Type.IsTypeParameter ? BoxKey(Get(key)) : Get(key);
        IrExpression zero = new IrExpression.Inject(Num(0), boxed.Type);
        if (key.Type.IsTypeParameter)
            zero = new IrExpression.Narrow(zero, key.Type);
        return Cond(And(new IrExpression.HasType(boxed, IrType.Number), Eq(new IrExpression.Narrow(boxed, IrType.Number), Num(0))),
            zero, Get(key));
    }

    private static IrExpression.Inject BoxKey(IrExpression key) => new IrExpression.Inject(key, IrType.Object.OrNull());

    private static IrExpression.SameValueHash KeyHash(IrExpression key) =>
        new IrExpression.SameValueHash(key.Type.IsTypeParameter ? BoxKey(key) : key);

    // slot = hash mod the slots' length, made non-negative.
    private static IEnumerable<IrStatement> FirstSlot(IrLocal slot, IrExpression hash, IrLocal slots) =>
    [
        Set(slot, Rem(hash, Length(Get(slots)))),
        If(Lt(Get(slot), Num(0)), Set(slot, Add(Get(slot), Length(Get(slots))))),
    ];

    // Linear probing, wrapping at the end.
    private static IrStatement[] NextSlot(IrLocal slot, IrLocal slots) =>
    [
        Set(slot, Add(Get(slot), Num(1))),
        If(Eq(Get(slot), Length(Get(slots))), Set(slot, Num(0))),
    ];

    // The tables of an empty collection, in field order: entries, hashes, order, live, slots.
    private static IrExpression[] EmptyTables(Collection c) =>
    [
        new IrExpression.NewArray(c.Entries, Num(FirstCapacity), new IrExpression.Null(c.Entry.OrNull())),
        new IrExpression.NewArray(IrType.ArrayOf(IrType.Number), Num(FirstCapacity), Num(0)),
        new IrExpression.NewArray(IrType.ArrayOf(IrType.Number), Num(FirstCapacity), Num(0)),
        new IrExpression.NewArray(IrType.ArrayOf(IrType.Boolean), Num(FirstCapacity), False),
        new IrExpression.NewArray(IrType.ArrayOf(IrType.Number), Num(FirstCapacity * 2), Num(0)),
    ];

    // What an unused element of a table holds: null, 0 or false.
    private static IrExpression Fill(IrType stored) => stored.Kind switch
    {
        IrTypeKind.Number => Num(0),
        IrTypeKind.Boolean => False,
        _ when stored.IsNullable => new IrExpression.Null(stored),
        _ => throw new ArgumentException($"A table of {Describe(stored)} has no empty element.", nameof(stored)),
    };

    private static IrExpression.GetField Used(IrExpression collection) => Field(collection, UsedField, IrType.Number);

    private static IrExpression LiveAt(IrExpression collection, IrExpression entry) =>
        IrCode.At(Field(collection, LiveField, IrType.ArrayOf(IrType.Boolean)), entry);

    private static IrExpression.GetField Field(IrExpression target, int field, IrType type) => new IrExpression.GetField(target, field, type);

    private static IrStatement.SetField SetField(IrExpression target, int field, IrExpression value) => new IrStatement.SetField(target, field, value);

    // An absent-only position is carried as object?. In a pair such as [null, string]
    // its common carrier is string?, so the read checks that narrower reference type.
    private static IrExpression PairSlot(IrExpression value, IrType slot) =>
        value.Type == slot ? value :
        // An element of `A extends number[]` is a number here, though its type is A's own.
        (slot.IsTypeParameter || value.Type.IsTypeParameter && slot.Kind != IrTypeKind.Object) && value.Type.Kind != IrTypeKind.Object
            ? new IrExpression.Narrow(new IrExpression.Inject(value, IrType.Object.OrNull()), slot) :
        value.Type.Kind == IrTypeKind.Object && slot.Kind != IrTypeKind.Object ? new IrExpression.Narrow(value, slot) :
        // `[].entries()`: a `never[]` holds nothing, and what it would give is of a class that nothing makes.
        value.Type.Kind == IrTypeKind.Class && slot.Kind is IrTypeKind.Number or IrTypeKind.Boolean
            ? new IrExpression.Narrow(new IrExpression.Inject(value, IrType.Object), slot) :
        new IrExpression.Inject(value, slot);

    private static string CollectionKind(Collection c) => c.IsMap ? "Map" : "Set";

    private static string CollectionName(Collection c, string operation) => Name(c.Name + "." + operation, c.Type);

    private static void RequireCollection(Collection c, IrExpression collection)
    {
        if (collection.Type != c.Type)
            throw new ArgumentException($"{Describe(collection.Type)} is not {Describe(c.Type)}.", nameof(collection));
    }

    private static void RequireKey(Collection c, IrExpression collection, IrExpression key)
    {
        RequireCollection(c, collection);
        if (key.Type != c.Key)
            throw new ArgumentException($"A key of {Describe(c.Type)} is {Describe(c.Key)}, not {Describe(key.Type)}.", nameof(key));
    }
}
