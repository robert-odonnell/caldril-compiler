using System.Globalization;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Array<T>'s methods over the raw VM array (10-arrays-and-strings.md section 3;
// 19-runtime-library-start.md). `T[]` is the VM array itself, so every method
// works in place on it or returns a new one, and aliases see every in-place
// change (INTRINSIC-ARRAY-008, -009).
//
// Helpers are specialized by element type and, where applicable, callback
// type. Their names include the closed types (such as
// "Array.map<number,fn2>"). A callback may declare fewer parameters than the
// method offers (the element, its index and the array, in that order), as
// TypeScript allows; it is called with as many as it declares, each of the
// offered type or, where the program says that type widens to it (a class
// instance to one of its bases), passed as that type (Accepts).
//
// These methods read the length once. They skip elements appended beyond that length.
// forEach, filter, some, every and reduce skip elements a callback removes before
// reaching them. map and findIndex trap on a missing element.
public sealed partial class RuntimeLibrary
{
    // A function value a helper calls back, of the program's function type
    // Signature (Function's type is IrType.FunctionOf of its index). Widens,
    // when given, says which offered types the callback may take as another:
    // Widens(offered, parameter) vouches that every value of the first is one
    // of the second with the same representation (IrExpression.Inject).
    public readonly record struct Callback(IrExpression Function, IrFunctionType Signature, Func<IrType, IrType, bool>? Widens = null);

    // Whether a callback of this signature can be called with the first of
    // the offered arguments: no more parameters than offered, each of the
    // offered type or one it widens to.
    public static bool Accepts(IrFunctionType signature, Func<IrType, IrType, bool>? widens, params IrType[] offered) =>
        signature.Parameters.Length <= offered.Length &&
        signature.Parameters.Select((type, position) => type == offered[position] || widens?.Invoke(offered[position], type) == true).All(static takes => takes);

    // Whether a type has a type parameter in it, which a closed helper cannot
    // name (a constructed generic class may have one in its arguments).
    public static bool IsOpen(IrType type) => type.Kind switch
    {
        IrTypeKind.ClassTypeParameter or IrTypeKind.FunctionTypeParameter or IrTypeKind.Constructed => true,
        IrTypeKind.Array => !type.IsByteArray && IsOpen(type.ElementType()),
        IrTypeKind.Task => IsOpen(type.TaskResult()),
        _ => false,
    };

    // Whether `===`, and so includes and indexOf, compares two elements. Of the types of a linked
    // module only a class has identity, which the caller knows.
    public static bool HasEquality(IrType element) =>
        element.Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.BigInt or IrTypeKind.Object or
            IrTypeKind.Shape or IrTypeKind.Class or IrTypeKind.Function or IrTypeKind.Array or IrTypeKind.Task or
            IrTypeKind.Foreign or IrTypeKind.Constructed or IrTypeKind.FunctionTypeParameter or IrTypeKind.ClassTypeParameter;

    // Whether join has a text for an element.
    public static bool HasText(IrType element) =>
        !element.IsNullable && element.Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.BigInt;

    // String(x) for a number, a boolean or a string.
    public static IrExpression TextOf(IrExpression value) => value.Type.Kind switch
    {
        IrTypeKind.String when !value.Type.IsNullable => value,
        IrTypeKind.Number => NumberText(value),
        IrTypeKind.BigInt when !value.Type.IsNullable => Intrinsic(IntrinsicId.FormatBuiltin, IrType.String,
            new IrExpression.TypeWitness(new ModuleTypeReference.Closed(
                new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.BigInt), ModuleNullability.NonNullable)),
                RuntimeTypeIdPurpose.ExactType), value),
        IrTypeKind.Boolean => Intrinsic(IntrinsicId.BoolToString, IrType.String, value),
        _ => throw new ArgumentException($"A {value.Type.Kind} value has no text here.", nameof(value)),
    };

    // ---- copying and slicing --------------------------------------------------------

    // [...a] and a.slice(): a new array of every element.
    public IrExpression ArrayCopy(IrExpression array) =>
        Invoke(Name("Array.copy", RequireArray(array.Type)), array.Type, [array], f =>
        {
            var a = f.Parameter("a", array.Type);
            return [Return(new IrExpression.ArraySlice(Get(a), Num(0), Length(Get(a))))];
        });

    // The elements in a new array of the type that this one is read at, which can be wider than its own:
    // an append converts what a slice would keep.
    public IrExpression ArrayWideCopy(IrExpression array) =>
        Invoke(Name("Array.wideCopy", RequireArray(array.Type)), array.Type, [array], f =>
        {
            var a = f.Parameter("a", array.Type);
            var result = f.Local("result", array.Type);
            return [Set(result, new IrExpression.ArrayLiteral(array.Type, [])), Do(new IrExpression.ArrayAppend(Get(result), Get(a))), Return(Get(result))];
        });

    // a.slice(start, end): an absent start is 0 and an absent end +Infinity;
    // a negative position counts from the end.
    public IrExpression ArraySlice(IrExpression array, IrExpression start, IrExpression end,
        IrType? destination = null, Func<IrExpression, IrExpression>? store = null)
    {
        var output = destination ?? array.Type;
        var input = RequireArray(array.Type);
        var name = store is null ? Name("Array.slice", input) : Name("Array.slice", input, output);
        return Invoke(name, output, [array, start, end], f =>
        {
            var a = f.Parameter("a", array.Type);
            var from = f.Parameter("start", IrType.Number);
            var to = f.Parameter("end", IrType.Number);
            var length = f.Local("length", IrType.Number);
            IrStatement[] result;
            if (store is null)
                result = [Return(new IrExpression.ArraySlice(Get(a), Get(from), Sub(Get(to), Get(from))))];
            else
            {
                var copied = f.Local("result", output);
                var item = store(new IrExpression.ArrayGet(Get(a), Get(from)));
                result =
                [
                    Set(copied, new IrExpression.ArrayLiteral(output, [])),
                    new IrStatement.Loop(Lt(Get(from), Get(to)),
                        [Do(new IrExpression.ArrayAppend(Get(copied), new IrExpression.ArrayLiteral(output, [item])))],
                        [Set(from, Add(Get(from), Num(1)))]),
                    Return(Get(copied)),
                ];
            }
            return
            [
                Set(length, Length(Get(a))),
                .. Clamp(from, length),
                .. Clamp(to, length),
                If(Lt(Get(to), Get(from)), Set(to, Get(from))),
                .. result,
            ];
        });
    }

    // a.concat(b, c), and [...a, x, ...b]: a new array of the parts' elements
    // in order; `parts` is an array of the arrays to join.
    public IrExpression ArrayConcat(IrExpression parts, IrExpression? destination = null, Func<IrExpression, IrExpression>? store = null)
    {
        // With T constrained to an array, the caller supplies a fresh output
        // at the proven constraint, and each part is read in that view.
        var arrayType = destination?.Type ?? parts.Type.ElementType();
        RequireArray(arrayType);
        var name = store is not null ? Name("Array.concatInto", parts.Type, arrayType) :
            destination is null ? Name("Array.concat", arrayType) : Name("Array.flattenInto", parts.Type, arrayType);
        return Invoke(name, arrayType, destination is null ? [parts] : [parts, destination], f =>
        {
            var arrays = f.Parameter("parts", parts.Type);
            var result = destination is null ? f.Local("result", arrayType) : f.Parameter("result", arrayType);
            var index = f.Local("index", IrType.Number);
            IrExpression part = IrCode.At(Get(arrays), Get(index));
            IrStatement[] append;
            if (store is not null)
            {
                var saved = f.Local("part", part.Type);
                append = [Set(saved, part), .. AppendConverted(f, result, Get(saved), store)];
            }
            else
            {
                if (part.Type != arrayType)
                    part = new IrExpression.Reinterpret(part, arrayType);
                append = [Do(new IrExpression.ArrayAppend(Get(result), part))];
            }
            return
            [
                .. destination is null ? new IrStatement[] { Set(result, new IrExpression.ArrayLiteral(arrayType, [])) } : [],
                Set(index, Num(0)),
                new IrStatement.Loop(Lt(Get(index), Length(Get(arrays))), [.. append], [Set(index, Add(Get(index), Num(1)))]),
                Return(Get(result)),
            ];
        });
    }

    private static IrStatement[] AppendConverted(IrFunctionBuilder f, IrLocal result, IrExpression part, Func<IrExpression, IrExpression> store)
    {
        var index = f.Local("item", IrType.Number);
        var item = store(IrCode.At(part, Get(index)));
        return [Set(index, Num(0)),
            While(Lt(Get(index), Length(part)),
                Do(new IrExpression.ArrayAppend(Get(result), new IrExpression.ArrayLiteral(result.Type, [item]))),
                Set(index, Add(Get(index), Num(1))))];
    }

    // a.pop(): removes the last element and returns it. An empty array gives the presence's
    // miss: undefined, or for `pop()!` the trap of a read outside the array (InvalidArray).
    public IrExpression ArrayPop(IrExpression array, Presence presence)
    {
        var result = presence.Carrier(RequireArray(array.Type).ElementType());
        return Invoke(Name(presence.Miss == PresenceMiss.Trap ? "Array.popPresent" : "Array.pop", array.Type), result, [array], f =>
        {
            var a = f.Parameter("a", array.Type);
            var last = f.Local("last", array.Type.ElementType());
            var length = f.Local("length", IrType.Number);
            return
            [
                Set(length, Sub(Length(Get(a)), Num(1))),
                .. MissingWhen(Lt(Get(length), Num(0)), presence, result),
                Set(last, IrCode.At(Get(a), Get(length))),
                Do(new IrExpression.ArrayTruncate(Get(a), Get(length))),
                Return(Presence.Found(Get(last), result)),
            ];
        });
    }

    // The early return of a miss. A producer whose miss traps reads outside the array instead.
    private static IrStatement[] MissingWhen(IrExpression empty, Presence presence, IrType result) =>
        presence.Miss == PresenceMiss.Trap ? [] : [If(empty, Return(presence.Missing(result)))];

    // ---- searching ------------------------------------------------------------------

    // a.includes(value, fromIndex): SameValueZero, so NaN is found and -0
    // matches +0. An absent fromIndex is 0; a negative one counts from the end.
    public IrExpression ArrayIncludes(IrExpression array, IrExpression value, IrExpression fromIndex) =>
        Invoke(Name("Array.includes", Comparable(array.Type), value.Type), IrType.Boolean, [array, value, fromIndex], f =>
            Search(f, array.Type, value.Type, sameValueZero: true));

    // a.indexOf(value, fromIndex): strict equality, so NaN is never found.
    public IrExpression ArrayIndexOf(IrExpression array, IrExpression value, IrExpression fromIndex) =>
        Invoke(Name("Array.indexOf", Comparable(array.Type), value.Type), IrType.Number, [array, value, fromIndex], f =>
            Search(f, array.Type, value.Type, sameValueZero: false));

    public IrExpression ArrayLastIndexOf(IrExpression array, IrExpression value, IrExpression fromIndex) =>
        Invoke(Name("Array.lastIndexOf", Comparable(array.Type), value.Type), IrType.Number, [array, value, fromIndex], f =>
            Search(f, array.Type, value.Type, sameValueZero: false, backwards: true));

    private static IEnumerable<IrStatement> Search(IrFunctionBuilder f, IrType arrayType, IrType searchType, bool sameValueZero, bool backwards = false)
    {
        var a = f.Parameter("a", arrayType);
        // spec: 03-profile.html §6. A read-only view can search for
        // a key outside the actual array's element type.
        var value = f.Parameter("value", searchType);
        var from = f.Parameter("fromIndex", IrType.Number);
        var length = f.Local("length", IrType.Number);
        // The stamped @to_object<T> boxes scalars and keeps reference identity.
        // Compare this carrier by the profile's rules even when T is itself a
        // union and two equal primitive values arrived in distinct boxes.
        var key = value.Type.IsTypeParameter ? f.Local("key", IrType.Object.OrNull()) : value;
        var element = f.Local("element", key.Type);
        IrExpression AsKey(IrExpression x) => x.Type == key.Type ? x : new IrExpression.Inject(x, key.Type);
        var matches = sameValueZero ? SameKey(element, key) : Eq(Get(element), Get(key));
        return
        [
            .. key == value ? Array.Empty<IrStatement>() : [Set(key, AsKey(Get(value)))],
            Set(length, Length(Get(a))),
            Set(from, ToIntegerOrInfinity(from)),
            If(Lt(Get(from), Num(0)), Set(from, Add(Get(length), Get(from)))),
            backwards ? If(Ge(Get(from), Get(length)), Set(from, Sub(Get(length), Num(1))))
                : If(Lt(Get(from), Num(0)), Set(from, Num(0))),
            While(backwards ? Ge(Get(from), Num(0)) : Lt(Get(from), Get(length)),
                Set(element, AsKey(IrCode.At(Get(a), Get(from)))),
                If(matches, Return(sameValueZero ? True : Get(from))),
                Set(from, Add(Get(from), Num(backwards ? -1 : 1)))),
            Return(sameValueZero ? False : Num(-1)),
        ];
    }

    // ---- text -----------------------------------------------------------------------

    // a.join(separator) for numbers, strings and booleans, each as String(x)
    // gives it; an absent separator is ",". Joined by halves, so that the
    // copying is O(n log n), not O(n²).
    public IrExpression ArrayJoin(IrExpression array, IrExpression separator, bool primitiveElements = false) =>
        Invoke(Name("Array.join", Textual(array.Type, primitiveElements)), IrType.String, [array, separator], f =>
        {
            var a = f.Parameter("a", array.Type);
            var by = f.Parameter("separator", IrType.String);
            return [Return(JoinRange(Get(a), Get(by), Num(0), Length(Get(a))))];
        });

    private IrExpression JoinRange(IrExpression array, IrExpression separator, IrExpression from, IrExpression to) =>
        Invoke(Name("Array.joinRange", array.Type), IrType.String, [array, separator, from, to], f =>
        {
            var a = f.Parameter("a", array.Type);
            var by = f.Parameter("separator", IrType.String);
            var low = f.Parameter("from", IrType.Number);
            var high = f.Parameter("to", IrType.Number);
            var middle = f.Local("middle", IrType.Number);
            return
            [
                If(Ge(Get(low), Get(high)), Return(Text(""))),
                If(Eq(Add(Get(low), Num(1)), Get(high)), Return(ElementText(IrCode.At(Get(a), Get(low))))),
                Set(middle, Floor(Div(Add(Get(low), Get(high)), Num(2)))),
                Return(Concat(Concat(JoinRange(Get(a), Get(by), Get(low), Get(middle)), Get(by)),
                    JoinRange(Get(a), Get(by), Get(middle), Get(high)))),
            ];
        });

    // The frontend has established that all possible elements have primitive
    // text. Inspect the element once, including a T with a primitive constraint.
    // An absent element writes no text, as JavaScript's join does (03-profile.html section 6).
    private IrExpression ElementText(IrExpression value)
    {
        if (HasText(value.Type))
            return TextOf(value);
        var nullable = IrType.Object.OrNull();
        var carrier = value.Type == nullable ? value : new IrExpression.Inject(value, nullable);
        return Invoke("Array.primitiveText", IrType.String, [carrier], f =>
        {
            var item = Get(f.Parameter("element", nullable));
            return [
                If(new IrExpression.IsNull(item), Return(Text(""))),
                If(new IrExpression.HasType(item, IrType.Number), Return(TextOf(new IrExpression.Narrow(item, IrType.Number)))),
                If(new IrExpression.HasType(item, IrType.Boolean), Return(TextOf(new IrExpression.Narrow(item, IrType.Boolean)))),
                If(new IrExpression.HasType(item, IrType.BigInt), Return(TextOf(new IrExpression.Narrow(item, IrType.BigInt)))),
                Return(new IrExpression.Narrow(item, IrType.String)),
            ];
        });
    }

    // ---- callbacks ------------------------------------------------------------------

    // a.forEach(f)
    public IrExpression ArrayForEach(IrExpression array, Callback callback) =>
        Invoke(Name("Array.forEach", Visited(array.Type, callback, null), callback.Function.Type), IrType.Void, [array, callback.Function], f =>
            Visit(f, array.Type, callback, null, static (_, call, _, _) => [Do(call)], static _ => null));

    // a.map(f): a new array of f's results.
    // @caldril-difference TSD-033
    public IrExpression ArrayMap(IrExpression array, Callback callback)
    {
        if (callback.Signature.Result.Kind is IrTypeKind.Void or IrTypeKind.ExitCode)
            throw new ArgumentException("map's callback must return a value.", nameof(callback));
        var resultType = IrType.ArrayOf(callback.Signature.Result);
        return Invoke(Name("Array.map", Visited(array.Type, callback, null), callback.Function.Type), resultType, [array, callback.Function], f =>
            Visit(f, array.Type, callback, resultType,
                (_, call, _, result) => [Do(new IrExpression.ArrayAppend(Get(result!), new IrExpression.ArrayLiteral(resultType, [call])))],
                static result => Get(result!), skipMissing: false));
    }

    // a.filter(predicate): a new array of the elements it keeps.
    public IrExpression ArrayFilter(IrExpression array, Callback predicate, IrType output,
        IrType? narrowedElement = null, Func<IrExpression, IrExpression>? store = null) =>
        Invoke(narrowedElement is { } narrowed
                ? Name("Array.filter", Visited(array.Type, predicate, IrType.Boolean), predicate.Function.Type, output, narrowed)
                : Name("Array.filter", Visited(array.Type, predicate, IrType.Boolean), predicate.Function.Type, output),
            output, [array, predicate.Function], f =>
            Visit(f, array.Type, predicate, output, (element, call, _, result) =>
            {
                IrExpression kept = Get(element);
                var target = narrowedElement ?? output.ElementType();
                if (kept.Type != target)
                    kept = NarrowElement(kept, target);
                return [If(call, Do(new IrExpression.ArrayAppend(Get(result!), new IrExpression.ArrayLiteral(output, [store?.Invoke(kept) ?? kept]))))];
            }, static result => Get(result!)));

    // An element as the type a predicate proved, checked.
    public static IrExpression NarrowElement(IrExpression kept, IrType target)
    {
        // Open parameters can instantiate at different storage types. Cross
        // between their witnesses through the same boxed slot as a union read.
        // spec: TypeScript profile section 3
        // Linked classes also need a checked cast through Object. Their
        // derivation is outside the backend's local class hierarchy.
        if (kept.Type.IsTypeParameter || target.IsTypeParameter && kept.Type.Kind != IrTypeKind.Object ||
            (kept.Type.IsForeign && target.Kind is (IrTypeKind.Foreign or IrTypeKind.Class) || kept.Type.Kind == IrTypeKind.Class && target.IsForeign) &&
            kept.Type.NonNull() != target.NonNull())
            kept = new IrExpression.Inject(kept, IrType.Object.OrNull());
        // A predicate can prove an element null, whose type is stored as an object's.
        // spec: CMP-HIL-010(1). The result array may admit absence
        // even though each retained object is known to be present.
        if (target.Kind == IrTypeKind.Object && (kept.Type.Kind != IrTypeKind.Object ||
            target.IsNullable && !kept.Type.IsNullable))
            return new IrExpression.Inject(kept, target);
        return kept.Type == target ? kept : new IrExpression.Narrow(kept, target);
    }

    // a.some(predicate)
    public IrExpression ArraySome(IrExpression array, Callback predicate) =>
        Invoke(Name("Array.some", Visited(array.Type, predicate, IrType.Boolean), predicate.Function.Type), IrType.Boolean, [array, predicate.Function], f =>
            Visit(f, array.Type, predicate, null, static (_, call, _, _) => [If(call, Return(True))], static _ => False));

    // a.every(predicate)
    public IrExpression ArrayEvery(IrExpression array, Callback predicate) =>
        Invoke(Name("Array.every", Visited(array.Type, predicate, IrType.Boolean), predicate.Function.Type), IrType.Boolean, [array, predicate.Function], f =>
            Visit(f, array.Type, predicate, null, static (_, call, _, _) => [If(Not(call), Return(False))], static _ => True));

    // a.findIndex(predicate): -1 when no element matches.
    public IrExpression ArrayFindIndex(IrExpression array, Callback predicate, bool last = false) =>
        Invoke(Name(last ? "Array.findLastIndex" : "Array.findIndex", Visited(array.Type, predicate, IrType.Boolean), predicate.Function.Type), IrType.Number, [array, predicate.Function], f =>
            Visit(f, array.Type, predicate, null, static (_, call, index, _) => [If(call, Return(Get(index)))], static _ => Num(-1), skipMissing: false, backwards: last));

    public IrExpression ArrayFind(IrExpression array, Callback predicate, bool last, Presence presence)
    {
        var result = presence.Carrier(HeldElement(array.Type));
        return Invoke(Name(last ? "Array.findLast" : "Array.find", Visited(array.Type, predicate, IrType.Boolean), predicate.Function.Type),
            result, [array, predicate.Function], f =>
                Visit(f, array.Type, predicate, null,
                    (element, call, _, _) => [If(call, Return(Presence.Found(Get(element), result)))],
                    _ => presence.Missing(result), skipMissing: false, backwards: last));
    }

    public IrExpression ArrayFlatMap(IrExpression array, Callback callback,
        IrType? destination = null, Func<IrExpression, IrExpression>? store = null)
    {
        var result = destination ?? callback.Signature.Result;
        return Invoke(Name("Array.flatMap", Visited(array.Type, callback, null), callback.Function.Type, result), result, [array, callback.Function], f =>
            Visit(f, array.Type, callback, result, (_, call, _, output) =>
            {
                if (store is null)
                    return [Do(new IrExpression.ArrayAppend(Get(output!), call))];
                var part = f.Local("mapped", call.Type);
                return [Set(part, call), .. AppendConverted(f, output!, Get(part), store)];
            }, output => Get(output!)));
    }

    // a.flat(depth) where only the values say which elements are arrays, and what those hold. `array` is the
    // array as an object, and `store` gives an element the type of the result's.
    public IrExpression ArrayFlat(IrExpression array, double depth, IrType output, Func<IrExpression, IrExpression> store) =>
        ArrayFlat(array, Num(depth), output, store);

    public IrExpression ArrayFlat(IrExpression array, IrExpression depth, IrType output, Func<IrExpression, IrExpression> store)
    {
        IrExpression Level(IrExpression source, IrExpression left, IrExpression into) =>
            Invoke(Name("Array.flatInto", output), IrType.Void, [source, left, into], f =>
            {
                var from = f.Parameter("source", IrType.Object);
                var levels = f.Parameter("levels", IrType.Number);
                var result = f.Parameter("result", output);
                var index = f.Local("index", IrType.Number);
                var item = f.Local("item", IrType.Object.OrNull());
                return
                [
                    Set(index, Num(0)),
                    While(Lt(Get(index), Length(Get(from))),
                        Set(item, new IrExpression.ArrayGetObject(Get(from), Get(index))),
                        IrCode.IfElse(And(Gt(Get(levels), Num(0)), IsArrayValue(Get(item))),
                            [Do(Level(new IrExpression.Narrow(Get(item), IrType.Object), Sub(Get(levels), Num(1)), Get(result)))],
                            [AppendTo(Get(result), store(Get(item)))]),
                        Set(index, Add(Get(index), Num(1)))),
                ];
            });
        return Invoke(Name("Array.flat", output), output, [array, depth], f =>
        {
            var source = f.Parameter("source", IrType.Object);
            var levels = f.Parameter("levels", IrType.Number);
            var result = f.Local("result", output);
            return [Set(result, new IrExpression.ArrayLiteral(output, [])), Do(Level(Get(source), Get(levels), Get(result))), Return(Get(result))];
        });
    }

    // a.flatMap(callback) where only the value that the callback returned says whether it is an array.
    public IrExpression ArrayFlatMapByValue(IrExpression array, Callback callback, IrType output, Func<IrExpression, IrExpression> store) =>
        Invoke(Name("Array.flatMapByValue", Visited(array.Type, callback, IrType.Object.OrNull()), callback.Function.Type, output), output, [array, callback.Function], f =>
        {
            return Visit(f, array.Type, callback, output, (_, call, _, result) =>
            {
                // Visit declares its parameters first, and they come before every local.
                var part = f.Local("mapped", IrType.Object.OrNull());
                var place = f.Local("place", IrType.Number);
                return [
                Set(part, call),
                IrCode.IfElse(IsArrayValue(Get(part)),
                    [
                        Set(place, Num(0)),
                        While(Lt(Get(place), Length(new IrExpression.Narrow(Get(part), IrType.Object))),
                            AppendTo(Get(result!), store(new IrExpression.ArrayGetObject(new IrExpression.Narrow(Get(part), IrType.Object), Get(place)))),
                            Set(place, Add(Get(place), Num(1)))),
                    ],
                    [AppendTo(Get(result!), store(Get(part)))]),
                ];
            }, static result => Get(result!));
        });

    private static IrExpression.Intrinsic IsArrayValue(IrExpression value) => new(IntrinsicId.IsArray, [value], IrType.Boolean);

    private static IrStatement AppendTo(IrExpression array, IrExpression item) =>
        Do(new IrExpression.ArrayAppend(array, new IrExpression.ArrayLiteral(array.Type, [item])));

    public IrExpression ArrayFromMap(IrExpression source, Callback callback)
    {
        var sized = source.Type.IsShape;
        var output = IrType.ArrayOf(callback.Signature.Result);
        return Invoke(Name("Array.from", source.Type, callback.Function.Type), output, [source, callback.Function], f =>
        {
            var input = f.Parameter("source", source.Type);
            var fn = f.Parameter("mapper", callback.Function.Type);
            var result = f.Local("result", output);
            var i = f.Local("index", IrType.Number);
            var count = sized ? f.Local("length", IrType.Number) : null;
            var length = count is null ? Length(Get(input)) : Get(count);
            IrExpression element = sized ? new IrExpression.Null(IrType.Object.OrNull()) : IrCode.At(Get(input), Get(i));
            return [
                // Both arguments have been evaluated. Snapshot a length object's length
                // now, while an array iterator continues to read the live array length.
                .. count is null ? Array.Empty<IrStatement>() : new IrStatement[] {
                    Set(count, new IrExpression.ShapeGet(Get(input), "length", IrType.Number)),
                    // @caldril-difference TSD-047
                    If(InvalidDenseLength(length), FailRange(InvalidLengthMessage)) },
                Set(result, new IrExpression.ArrayLiteral(output, [])), Set(i, Num(0)),
                While(Lt(Get(i), length), Do(new IrExpression.ArrayAppend(Get(result),
                    new IrExpression.ArrayLiteral(output, [CallBack(fn, callback, element, Get(i))]))), Set(i, Add(Get(i), Num(1)))),
                Return(Get(result)),
            ];
        });
    }

    // a.reduce(f): the first element is the initial value; an empty array
    // fails with a TypeError, which the program can catch.
    public IrExpression ArrayReduce(IrExpression array, Callback callback, bool backwards = false)
    {
        var element = HeldElement(array.Type);
        var result = callback.Signature.Result;
        if (!Accepts(callback.Signature, callback.Widens, result, element, IrType.Number, array.Type) || result != element && !element.IsTypeParameter)
            throw new ArgumentException("reduce's callback does not take and return the element type.", nameof(callback));
        return Invoke(Name(backwards ? "Array.reduceRight" : "Array.reduce", RequireHeldArray(array.Type), callback.Function.Type), result, [array, callback.Function], f =>
            Reduce(f, array.Type, callback, withInitial: false, backwards));
    }

    // a.reduce(f, initial)
    public IrExpression ArrayReduce(IrExpression array, Callback callback, IrExpression initial, bool backwards = false)
    {
        var result = callback.Signature.Result;
        if (!Accepts(callback.Signature, callback.Widens, result, HeldElement(array.Type), IrType.Number, array.Type) || initial.Type != result)
            throw new ArgumentException("reduce's callback does not take and return the initial value's type.", nameof(callback));
        return Invoke(Name(backwards ? "Array.reduceRightFrom" : "Array.reduceFrom", RequireHeldArray(array.Type), callback.Function.Type), result, [array, callback.Function, initial], f =>
            Reduce(f, array.Type, callback, withInitial: true, backwards));
    }

    // The loop forEach, map, filter, some, every and findIndex share: over the
    // indices below the length at the start, calling back with the element,
    // its index and the array, as many as the callback takes. A method that
    // collects names the collected array's type: it starts empty, and `step`
    // and `result` receive it.
    private static List<IrStatement> Visit(IrFunctionBuilder f, IrType arrayType, Callback callback, IrType? collected,
        Func<IrLocal, IrExpression, IrLocal, IrLocal?, IEnumerable<IrStatement>> step, Func<IrLocal?, IrExpression?> result,
        bool skipMissing = true, bool backwards = false)
    {
        var a = f.Parameter("a", arrayType);
        var function = f.Parameter("callback", callback.Function.Type);
        var length = f.Local("length", IrType.Number);
        var index = f.Local("index", IrType.Number);
        var element = f.Local("element", HeldElement(arrayType));
        var collection = collected is { } type ? f.Local("result", type) : null;
        var call = CallBack(function, callback, Get(element), Get(index), Get(a));
        IrStatement[] visit = [Set(element, HeldAt(Get(a), Get(index))), .. step(element, call, index, collection)];
        IrStatement[] body = [new IrStatement.If(Lt(Get(index), Length(Get(a))), [.. visit],
            // @caldril-difference TSD-033
            skipMissing ? [] : [new IrStatement.Trap(TrapCode.InvalidArray, "The callback made the array shorter, so the next element is gone. Walk a copy, as in '[...a]'.")])];
        var statements = new List<IrStatement>();
        if (collection is not null)
            statements.Add(Set(collection, new IrExpression.ArrayLiteral(collection.Type, [])));
        statements.Add(Set(length, Length(Get(a))));
        statements.Add(Set(index, backwards ? Sub(Get(length), Num(1)) : Num(0)));
        statements.Add(new IrStatement.Loop(backwards ? Ge(Get(index), Num(0)) : Lt(Get(index), Get(length)), [.. body],
            [Set(index, Add(Get(index), Num(backwards ? -1 : 1)))]));
        statements.Add(result(collection) is { } value ? Return(value) : new IrStatement.Return(null));
        return statements;
    }

    private List<IrStatement> Reduce(IrFunctionBuilder f, IrType arrayType, Callback callback, bool withInitial, bool backwards)
    {
        var a = f.Parameter("a", arrayType);
        var function = f.Parameter("callback", callback.Function.Type);
        var accumulator = withInitial ? f.Parameter("initial", callback.Signature.Result) : f.Local("accumulator", callback.Signature.Result);
        var length = f.Local("length", IrType.Number);
        var index = f.Local("index", IrType.Number);
        var next = Add(Get(index), Num(backwards ? -1 : 1));
        var statements = new List<IrStatement>
        {
            Set(length, Length(Get(a))),
            Set(index, backwards ? Sub(Get(length), Num(1)) : Num(0)),
        };
        if (!withInitial)
        {
            statements.Add(If(Eq(Get(length), Num(0)), FailType("Reduce of empty array with no initial value")));
            // spec: 03-profile.html §6. Widen only the first read to the
            // accumulator type. Later iterations may return a different arm.
            IrExpression first = HeldAt(Get(a), Get(index));
            if (first.Type != accumulator.Type)
            {
                first = new IrExpression.Inject(first, IrType.Object.OrNull());
                if (first.Type != accumulator.Type)
                    first = new IrExpression.Narrow(first, accumulator.Type);
            }
            statements.Add(Set(accumulator, first));
            statements.Add(Set(index, next));
        }
        statements.Add(new IrStatement.Loop(backwards ? Ge(Get(index), Num(0)) : Lt(Get(index), Get(length)),
            [If(Lt(Get(index), Length(Get(a))),
                Set(accumulator, CallBack(function, callback, Get(accumulator), HeldAt(Get(a), Get(index)), Get(index), Get(a))))],
            [Set(index, next)]));
        statements.Add(Return(Get(accumulator)));
        return statements;
    }

    // ---- sorting --------------------------------------------------------------------

    // 03-profile.html section 6: the default typed-array order is numeric.
    public IrExpression ArraySortNumeric(IrExpression array) =>
        Invoke(Name("TypedArray.sortNumeric", array.Type), array.Type, [array], f =>
        {
            var a = f.Parameter("a", array.Type);
            return MergeSort(f, a, (left, right) => left.Type == IrType.BigInt
                ? Gt(new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.BigIntCompare, IrType.Int32, left, right)), Num(0))
                : Or(And(Ne(left, left), Eq(right, right)),
                    Or(Gt(left, right), And(And(Eq(left, Num(0)), Eq(right, Num(0))),
                        Gt(Div(Num(1), left), Div(Num(1), right))))));
        });

    public IrExpression ArraySortStrings(IrExpression array, bool copy = false, Func<IrExpression, IrExpression>? text = null,
        IrType? destination = null, Func<IrExpression, IrExpression>? store = null)
    {
        var result = destination ?? array.Type;
        var element = RequireArray(result).ElementType();
        if (element != IrType.String && !element.IsTypeParameter && text is null)
            throw new ArgumentException("Sorting without a comparator requires string elements.", nameof(array));
        IrExpression AsString(IrExpression value) =>
            text?.Invoke(value) ?? (element == IrType.String ? value : new IrExpression.Narrow(new IrExpression.Inject(value, IrType.Object.OrNull()), IrType.String));
        return Invoke(Name(copy ? "Array.toSortedStrings" : "Array.sortStrings", array.Type, result), result, [array], f =>
        {
            var source = f.Parameter("a", array.Type);
            var a = copy ? f.Local("result", result) : source;
            return [.. copy ? new IrStatement[] { Set(a, WholeCopy(source, destination, store)) } : [],
                .. MergeSort(f, a, (left, right) => Gt(UnitCompare(AsString(left), AsString(right)), Num(0)))];
        });
    }

    // A bottom-up merge sort between the array and one scratch copy, written
    // back into the array if the last pass left the result in the copy.
    // `after(x, y)` says that x, met first, belongs after y.
    private static IEnumerable<IrStatement> MergeSort(IrFunctionBuilder f, IrLocal a, Func<IrExpression, IrExpression, IrExpression> after)
    {
        var type = a.Type;
        var length = f.Local("length", IrType.Number);
        var source = f.Local("source", type);
        var target = f.Local("target", type);
        var swap = f.Local("swap", type);
        var width = f.Local("width", IrType.Number);
        var low = f.Local("low", IrType.Number);
        var middle = f.Local("middle", IrType.Number);
        var high = f.Local("high", IrType.Number);
        var left = f.Local("left", IrType.Number);
        var right = f.Local("right", IrType.Number);
        var next = f.Local("next", IrType.Number);
        static IrExpression Smaller(IrExpression x, IrLocal y) => Cond(Lt(x, Get(y)), x, Get(y));
        static IrStatement Increment(IrLocal local) => Set(local, Add(Get(local), Num(1)));
        return
        [
            Set(length, Length(Get(a))),
            If(Lt(Get(length), Num(2)), Return(Get(a))),
            Set(source, Get(a)),
            Set(target, new IrExpression.ArraySlice(Get(source), Num(0), Get(length))),
            Set(width, Num(1)),
            While(Lt(Get(width), Get(length)),
                Set(low, Num(0)),
                While(Lt(Get(low), Get(length)),
                    Set(middle, Smaller(Add(Get(low), Get(width)), length)),
                    Set(high, Smaller(Add(Get(low), Mul(Get(width), Num(2))), length)),
                    Set(left, Get(low)),
                    Set(right, Get(middle)),
                    Set(next, Get(low)),
                    While(Lt(Get(next), Get(high)),
                        IfElse(And(Lt(Get(left), Get(middle)), Or(Ge(Get(right), Get(high)), Not(after(IrCode.At(Get(source), Get(left)), IrCode.At(Get(source), Get(right)))))),
                            [Store(Get(target), Get(next), IrCode.At(Get(source), Get(left))), Increment(left)],
                            [Store(Get(target), Get(next), IrCode.At(Get(source), Get(right))), Increment(right)]),
                        Increment(next)),
                    Set(low, Get(high))),
                Set(swap, Get(source)),
                Set(source, Get(target)),
                Set(target, Get(swap)),
                Set(width, Mul(Get(width), Num(2)))),
            If(Ne(Get(source), Get(a)),
                Set(next, Num(0)),
                While(Lt(Get(next), Get(length)),
                    Store(Get(a), Get(next), IrCode.At(Get(source), Get(next))),
                    Increment(next))),
            Return(Get(a)),
        ];
    }

    // ---- helpers --------------------------------------------------------------------

    // A relative position (slice's start and end) as an index from 0 to the
    // length: ToIntegerOrInfinity, counted from the end when negative.
    internal static IEnumerable<IrStatement> Clamp(IrLocal position, IrLocal length) =>
    [
        Set(position, ToIntegerOrInfinity(position)),
        If(Lt(Get(position), Num(0)), Set(position, Add(Get(length), Get(position)))),
        If(Lt(Get(position), Num(0)), Set(position, Num(0))),
        If(Gt(Get(position), Get(length)), Set(position, Get(length))),
    ];

    // The callback's call with the first of the offered arguments, each as
    // the parameter's type.
    private static IrExpression.CallValue CallBack(IrLocal function, Callback callback, params IrExpression[] offered)
    {
        var parameters = callback.Signature.Parameters;
        return new(Get(function),
            [.. offered.Take(parameters.Length).Select((value, position) =>
                value.Type == parameters[position] ? value : new IrExpression.Inject(value, parameters[position]))],
            callback.Signature.Result);
    }

    private IrType RequireArray(IrType arrayType)
    {
        if (!arrayType.IsArray || arrayType.IsByteArray || arrayType.IsNullable)
            throw new ArgumentException($"{Describe(arrayType)} is not an array of T.", nameof(arrayType));
        if (ContainsParameter(arrayType))
            throw new ArgumentException($"{Describe(arrayType)} has an unbound type parameter.", nameof(arrayType));
        return arrayType;
    }

    // spec: TS-ARRAY-015(7). A visit also takes an array held as an object, of whatever element type: each
    // element is then an unknown value. Such a visit offers no array to the callback.
    private IrType RequireHeldArray(IrType arrayType) => arrayType == IrType.Object ? arrayType : RequireArray(arrayType);

    private static IrType HeldElement(IrType arrayType) => arrayType == IrType.Object ? IrType.Object.OrNull() : arrayType.ElementType();

    private static IrExpression HeldAt(IrExpression array, IrExpression index) =>
        array.Type == IrType.Object ? new IrExpression.ArrayGetObject(array, index) : IrCode.At(array, index);

    private IrType Comparable(IrType arrayType) =>
        HasEquality(RequireArray(arrayType).ElementType()) ? arrayType : throw new ArgumentException($"{Describe(arrayType)}'s elements have no equality here.", nameof(arrayType));

    private IrType Textual(IrType arrayType, bool primitiveElements) =>
        HasText(RequireArray(arrayType).ElementType()) || primitiveElements &&
            (arrayType.ElementType().IsTypeParameter || arrayType.ElementType() == IrType.Object) ? arrayType : throw new ArgumentException($"{Describe(arrayType)}'s elements have no text here.", nameof(arrayType));

    // The array type of a method that calls back with the element, its index
    // and the array, after checking that the callback takes them and returns
    // the type the method needs (any, for null).
    private IrType Visited(IrType arrayType, Callback callback, IrType? result)
    {
        RequireHeldArray(arrayType);
        if (callback.Function.Type.Kind != IrTypeKind.Function)
            throw new ArgumentException("A callback is a function value.", nameof(callback));
        if (!Accepts(callback.Signature, callback.Widens, HeldElement(arrayType), IrType.Number, arrayType))
            throw new ArgumentException($"The callback does not take the elements of {Describe(arrayType)}.", nameof(callback));
        if (result is { } expected && callback.Signature.Result != expected)
            throw new ArgumentException($"The callback must return a {expected.Kind}.", nameof(callback));
        return arrayType;
    }

    // A helper's name, unique for its types: "Array.map<number[],fn2>".
    private static string Name(string operation, params IrType[] types) =>
        operation + "<" + string.Join(",", types.Select(Describe)) + ">";

    private static string Describe(IrType type) => type.Kind switch
    {
        IrTypeKind.Number => "number",
        IrTypeKind.Boolean => "boolean",
        IrTypeKind.String => "string",
        IrTypeKind.Class => "class" + type.Index.ToString(CultureInfo.InvariantCulture),
        IrTypeKind.Function => "fn" + type.Index.ToString(CultureInfo.InvariantCulture),
        IrTypeKind.Task => "task(" + Describe(type.TaskResult()) + ")",
        IrTypeKind.Array => type.IsByteArray ? "bytes" : Describe(type.ElementType()) + "[]",
        _ => type.Kind + type.Index.ToString(CultureInfo.InvariantCulture),
    } + (type.IsNullable ? "?" : "");
}
