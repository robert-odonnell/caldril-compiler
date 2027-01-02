using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: VM-LAYOUT-011(5). Follow aliases to their uses.
        // A capture keeps the proof only if every reader keeps it.
        private bool ReadsOnly(Variable parameter) =>
            !parameter.Changes && ReadsOnly(parameter.Owner, new Operand.Named(parameter));

        private bool ReadsOnly(Function code, Operand source, bool restItems = false)
        {
            HashSet<(Function, Operand)> seen = [];
            Queue<(Function, Operand)> pending = new();
            pending.Enqueue((code, source));
            while (pending.TryDequeue(out var current))
            {
                var (scope, alias) = current;
                if (!seen.Add(current)) continue;
                if (alias is Operand.Named { Variable: var variable })
                {
                    if (variable.Changes) return false;
                    if (variable.IsCaptured)
                        foreach (var child in owner.program.Functions.Where(f => f.Captures.Contains(variable)))
                            pending.Enqueue((child, alias));
                }
                if (alias is Operand.Named named)
                    foreach (var load in owner.StepsOf(scope))
                        if (load.Kind == OpKind.Load && load.Variable == named.Variable) pending.Enqueue((scope, load.Result!));
                foreach (var op in owner.Consumers(scope, alias))
                {
                    if (op.Kind is OpKind.View or OpKind.Narrow or OpKind.Claim && op.Result != null)
                        pending.Enqueue((scope, op.Result));
                    else if (op.Kind == OpKind.Store && op.Variable is { Changes: false } local)
                        pending.Enqueue((scope, new Operand.Named(local)));
                    // For a rest pack, follow each extracted array too. A read
                    // of the pack alone says nothing about writes to its items.
                    else if (restItems)
                    {
                        if (op.Kind == OpKind.Read && op.Name == "length") continue;
                        if (op is { Kind: OpKind.Read, Name: "at", Result: { } method } &&
                            owner.Consumers(scope, method) is [var call] && call.Held == method && ReadsArrayMethod(call, alias)) continue;
                        if (op is { Target: Target.Library { Name: "Array.at" or "ReadonlyArray.at" }, Result: { } at } &&
                            ReadsArrayMethod(op, alias) && ReadsOnly(scope, at)) continue;
                        if (op is { Kind: OpKind.ReadAt, Result: { } item, Operands: [var pack, _] } &&
                            pack == alias && ReadsOnly(scope, item)) continue;
                        return false;
                    }
                    else if (op.Kind == OpKind.Read && op.Name == "length" ||
                        op.Kind is OpKind.ForEach or OpKind.ReadAt or OpKind.TypeOf or OpKind.Same or
                            OpKind.Absent or OpKind.Missing or OpKind.Truth)
                        continue;
                    // spec: VM-LAYOUT-011(5). Saving the method before
                    // argument evaluation is also a read when the only
                    // consumer invokes that method on the same array.
                    else if (op is { Kind: OpKind.Read, Result: { } held, Operands: [var baseArray] } && baseArray == alias &&
                        owner.Consumers(scope, held) is [var use] &&
                        use.Held == held && op.Name == use.Name && ReadsArrayMethod(use, alias, pending))
                        continue;
                    else if (ReadsArrayMethod(op, alias, pending) ||
                        op.Kind == OpKind.Array && op.Parts.Where(p => p.Value == alias).All(p => p.Kind == PartKind.Spread) ||
                        op.Target is Target.One && op.Parts is [{ Kind: PartKind.Spread } spread] && spread.Value == alias && !op.Operands.Contains(alias))
                        continue;
                    else if (op.Target is Target.One { Function: var called } && !op.Operands.Contains(alias) &&
                        op.Parts.All(p => p.Kind == PartKind.Item) && !called.Parameters.Any(p => p.IsRest))
                    {
                        for (var i = 0; i < op.Parts.Count && i < called.Parameters.Count; i++)
                            if (op.Parts[i].Value == alias)
                                pending.Enqueue((called, new Operand.Named(called.Parameters[i])));
                    }
                    else if (!ArrayFlow(scope, op, alias, pending)) return false;
                }
            }
            return true;
        }

        private readonly Dictionary<int, IrLocal> joining = [];
        private readonly Dictionary<int, (IrType Type, IrLocal Length)> filling = [];

        // A new Array(n) seen only by its own full fill never exposes a hole. Check the length
        // before evaluating the argument of fill, then make the dense array in one operation.
        private bool DeferredArray(Op op)
        {
            if (op.Result is not { } array) return false;
            var type = TypeOf(array.Type);
            if (!type.IsArray) return false;
            // spec: CMP-HIL-009. Save the checked length before evaluating
            // the separator. The only consumer sees no elements or keys.
            if (op.Parts is [{ Kind: PartKind.Item } size] &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(array) &&
                    // An effectful separator saves the method before the call.
                    !(s is { Kind: OpKind.Read, Name: "join", Detail: "method", Result: { } held } && methods.Contains(held.Id)))
                    .Take(2).ToArray() is
                    [{ Target: Target.Library { Name: "Array.join" }, Operands: [var receiver] }] && receiver == array &&
                Value(size.Value) is { Type.Kind: IrTypeKind.Number } count)
            {
                var saved = Local("length", IrType.Number);
                body.Add(Set(saved, count));
                ValidLength(Get(saved));
                joining.Add(array.Id, saved);
                return true;
            }
            if (!owner.StepsOf(function).Any(step => step is { Target: Target.Library { Name: "Array.fill" },
                Operands: [var target], Parts: [{ Kind: PartKind.Item }] } && target == array)) return false;
            IrExpression length;
            if (op.Parts is [{ Kind: PartKind.Item } arg] && Value(arg.Value) is { Type.Kind: IrTypeKind.Number } number)
                length = number;
            else if (SpreadArguments(op) is { } pack)
            {
                // spec: TS-ARRAY-013(13). After spreading, one number
                // means a length. Otherwise every argument is an item.
                var first = Supplied(pack, 0);
                length = Cond(And(Eq(Length(pack), Num(1)), Is(first, IrTypeOfKind.Number)),
                    Fit(first, IrType.Number), Length(pack));
            }
            else return false;
            var n = Local("length", IrType.Number);
            body.Add(Set(n, length));
            ValidLength(Get(n));
            filling.Add(array.Id, (type, n));
            return true;
        }

        private void ValidLength(IrExpression length)
        {
            RangeError(Not(And(And(Ge(length, Num(0)), Le(length, Num(uint.MaxValue))), Eq(Trunc(length), length))), "Invalid array length");
            body.Add(IrCode.If(Gt(length, Num(int.MaxValue)),
                new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: InRange for a VM array length")));
        }

        // spec: OPCODE-010(3). Normalize the relative index once, then
        // let TRY_ELEM make the same checked read as an optional subscript.
        private IrExpression RelativeRead(IrExpression array, IrExpression index)
        {
            var element = array.Type.ElementType();
            var presence = Presence.OrAbsent;
            if (array.Type.IsByteArray || array.Type.IsNullable || element.IsTypeParameter || element.Kind == IrTypeKind.Object)
                return owner.library.ArrayAt(array, index, presence);

            var source = Local("array", array.Type);
            var position = Local("index", IrType.Number);
            var list = Get(source);
            var key = Get(position);
            var type = presence.Carrier(element);
            var valid = And(Ge(key, Num(0)), Eq(Trunc(key), key));
            return new IrExpression.Sequence([
                Set(source, array),
                Set(position, index),
                Set(position, Cond(Ne(key, key), Num(0), Trunc(key))),
                IrCode.If(Lt(key, Num(0)), Set(position, Add(key, Length(list)))),
            ], Cond(And(valid, Lt(key, Length(list))),
                Presence.Found(At(list, key), type), presence.Missing(type)));
        }

        private IrExpression ReplaceAt(IrExpression list, IrExpression index, IrExpression value)
        {
            if (index.Type != IrType.Number) throw new NotYetException("an array position that needs conversion");
            var offset = Cond(Ne(index, index), Num(0), Trunc(index));
            var position = Cond(Lt(offset, Num(0)), Add(Length(list), offset), offset);
            RangeError(Or(Lt(position, Num(0)), Ge(position, Length(list))), "Invalid index");
            return owner.library.ArrayWith(list, position, Fit(value, list.Type.ElementType()));
        }

        // An erased iterable uses the same cursor as for-of. An array-like
        // object with only a length needs a different operation.
        private static bool FromIterable(Op op, IrType input) =>
            !input.IsNullable && (input.Kind is IrTypeKind.Class or IrTypeKind.Shape ||
                input.Kind == IrTypeKind.Object && op.Parts is [var source, ..] &&
                source.Value.TypeOf.Shape?.Value.Arms.All(t => Hil.HilShapes.IsIterable(t) ||
                    // spec: TS-ITERATION-006(22). A fallback such as []
                    // can have different slots. Open the selected iterable.
                    t == Caldril.Shapes.Ty.String || t is Caldril.Shapes.Sequence or Hil.HilShapes.Builtin { Name: "Set" or "Map" }) == true);

        // spec: TS-ARRAY-012(5). A set and an array have different
        // storage even when they yield the same type of element.
        private IrExpression? FromChoice(Op op, IrExpression source, IrType array)
        {
            if (source.Type.Kind != IrTypeKind.Object ||
                op.Parts[0].Value.TypeOf.Shape?.Value.Arms is not { } arms) return null;
            var types = arms.Select(owner.TypeOf).Distinct().ToArray();
            if (types.Length < 2 || !types.Contains(array)) return null;
            IrExpression result = owner.library.ArrayCopy(Fit(source, array));
            foreach (var type in types)
            {
                if (type == array) continue;
                if (owner.TableOf(type) is not { IsMap: false, IsWeak: false } set || set.Key != array.ElementType())
                    return null;
                result = Cond(new IrExpression.HasType(source, type),
                    owner.library.CollectionKeys(set, new IrExpression.Narrow(source, type)), result);
            }
            return result;
        }

        // spec: TS-ARRAY-012(7). An object with a length and no iterator
        // gives its numbered items, whatever else it holds.
        private static bool HasLength(Op op, IrExpression input) =>
            OpenArrayLike(op, input) || !input.Type.IsNullable && op.Parts is [var source, ..] &&
            source.Value.TypeOf.Shape?.Value.Arms.ToArray() is [Caldril.Shapes.View view] && !Hil.HilShapes.IsIterable(view) &&
            view.Ordered.Any(m => m.Key is { Kind: Caldril.Shapes.KeyKind.Text, Name: "length" });

        private IrExpression NewArray(Op op)
        {
            var type = StorageOf(op);
            if (!type.IsArray) throw new NotYetException("an array constructor without its item type");
            // spec: TS-ARRAY-012(1). Each argument to of is an item.
            if (op.Target is Target.Library { Name: "Array.of" }) return Gather(op, type);
            if (snapshots.TryGetValue(op, out var snapshot)) return snapshot;
            var args = Arguments(op);
            var element = type.ElementType();
            if (op.Target is Target.Library { Name: "Array.from" })
            {
                if (args is [var input, var mapper, ..] && args.Length <= 3 && mapper.Type.Kind == IrTypeKind.Function)
                {
                    var thisArg = args.Length == 3 ? args[2] : null;
                    if (op.Parts is [{ Value: var mappedSource }, _, ..] && MappedHandle(mappedSource) is { } hostMap)
                        input = NativeIteration(hostMap, input);
                    if (input.Type == IrType.String) input = Collect(input, IrType.ArrayOf(IrType.String));
                    if (owner.ByteKind(input.Type) is { } mapped && mapped.IsTypedArray())
                        return MapBytes(input, mapped, mapper, element, thisArg);
                    if (input.Type.IsArray) return owner.library.ArrayFromMap(input,
                        ArrayCallback(mapper, [input.Type.ElementType(), IrType.Number], element, thisArg: thisArg));
                    if (HasLength(op, input) && !LengthOnly(input))
                        return MapCursor(input, mapper, element, thisArg, arrayLike: true);
                    if (owner.TableOf(input.Type) is { IsWeak: false } live)
                        return MapCollection(input, live, mapper, element, thisArg);
                    // A closed length-only object supplies undefined at each position.
                    if (LengthOnly(input))
                        return owner.library.ArrayFromMap(Sized(input), ArrayCallback(mapper, [Any, IrType.Number], element, thisArg: thisArg));
                    if (FromIterable(op, input.Type))
                        return MapCursor(input, mapper, element, thisArg);
                }
                if (args is not [var source]) throw new NotYetException("Array.from with a callback");
                if (op.Parts is [{ Kind: PartKind.Item } sequence]) source = IterationSource(sequence.Value, source);
                if (owner.ByteKind(source.Type) is { } kind && kind.IsTypedArray())
                    return Fit(ByteSnapshot(source, kind), type);
                if (source.Type == type) return owner.library.ArrayCopy(source);
                if (FromChoice(op, source, type) is { } choice) return choice;
                if (source.Type.IsArray || source.Type == IrType.String || source.Type == owner.iterator) return Collect(source, type);
                // spec: TS-ARRAY-012(7). Array.from owns its slots.
                // Convert the keys into them, preserving the Set's storage.
                if (LengthOnly(source) && element.IsNullable)
                    return new IrExpression.NewArray(type, ReadLength(source), new IrExpression.Null(element));
                if (HasLength(op, source))
                    return MapCursor(source, null, element, arrayLike: true);
                if (owner.TableOf(source.Type) is not null) return Collect(source, type);
                if (FromIterable(op, source.Type)) return Collect(source, type);
                throw new NotYetException("Array.from an iterable");
            }
            if (op.Target is Target.Library { Name: "Array" } && args is [var length])
            {
                if (length.Type.Kind == IrTypeKind.Object) throw new NotYetException("a possible array length");
                if (length.Type == IrType.Number)
                {
                    ValidLength(length);
                    if (op.Detail == "initialized in order") return ArrayOf(element);
                    // spec: TS-ARRAY-013(6)
                    // A fresh array used only for reads of its missing items has
                    // no observable keys or length. Each index gives undefined.
                    if (op.Result is { } fresh && owner.Consumers(function, fresh)
                        .All(s => s.Kind == OpKind.ReadAt && s.Operands[0] == fresh && StorageOf(s).IsNullable &&
                            (s.Relies & (Relies.InRange | Relies.Unchanged)) == 0)) return ArrayOf(element);
                    if (op.Result is { } result && (op.Detail == "filled next" || OnlySizeOrMissingItems(result, element.IsNullable)))
                    {
                        // Only the size can be observed before the fill. Never
                        // expose a synthetic element through a read or alias.
                        IrExpression? initial = element.IsNullable ? new IrExpression.Null(element) :
                            element == IrType.Number ? Num(0) : element == IrType.Boolean ? False :
                            element == IrType.String ? Text("") : null;
                        if (initial != null) return new IrExpression.NewArray(type, length, initial);
                    }
                    body.Add(IrCode.If(Ne(length, Num(0)), new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: NoHoles")));
                    return ArrayOf(element);
                }
            }
            return ArrayOf(element, [.. args.Select(a => Fit(a, element))]);
        }

        private bool OnlySizeOrMissingItems(Operand source, bool nullable)
        {
            var uses = owner.Consumers(function, source);
            if (uses is [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } local }] &&
                !IsKept(local) && !owner.forward.Contains(local))
            {
                // A load through the variable slot is not a direct operand use.
                if (owner.StepsOf(function).Any(s => s.Kind == OpKind.Load && s.Variable == local)) return false;
                source = new Operand.Named(local);
                uses = owner.Consumers(function, source);
            }
            return uses.Count != 0 && uses.All(use => use.Operands is [var input, ..] && input == source &&
                (use is { Kind: OpKind.Read, Name: "length" } or { Target: Target.Library { Name: "Array.keys" } } ||
                 nullable && use.Kind == OpKind.ReadAt && (use.Relies & (Relies.InRange | Relies.Unchanged)) == 0));
        }

        private IrExpression ReadLength(IrExpression source)
        {
            // Array.from reads the length once, truncating positive fractions and
            // treating NaN and negative lengths as zero.
            var count = Local("count", IrType.Number);
            body.Add(Set(count, new IrExpression.GetField(source, 0, IrType.Number)));
            body.Add(Set(count, Cond(Gt(Get(count), Num(0)), Trunc(Get(count)), Num(0))));
            ValidLength(Get(count));
            return Get(count);
        }

        private IrExpression Sized(IrExpression source)
        {
            var held = new IrExpression.New(source.Type.Index, null, [ReadLength(source)]);
            var field = new Caldril.Shapes.Member(new Caldril.Shapes.Key("length"), Caldril.Shapes.Ty.Number);
            return Fit(held, owner.Interface(new Caldril.Shapes.View([field])));
        }

        private IrExpression ArrayItems(Op op) => Gather(op, ArrayStorage(op, StorageOf(op)));

        private IrExpression Gather(Op op, IrType type)
        {
            if (!type.IsArray) throw new NotYetException("a literal without an array type");
            var element = type.ElementType();
            // spec: INTRINSIC-CORE-003(1). The
            // instantiated element may use a different representation.
            // Check absence and cast to that slot before constructing it.
            IrExpression Item(IrExpression value) => Fit(value, element);
            if (op.Parts.All(p => p.Kind == PartKind.Item))
                return ArrayOf(element, [.. op.Parts.Select(p => Item(Value(p.Value)))]);
            var result = Local("items", type);
            var first = true;
            for (var i = 0; i < op.Parts.Count; ++i)
            {
                var part = op.Parts[i];
                if (part.Kind == PartKind.Hole) throw new NotYetException("an array with a hole");
                var snapshot = part.Value is Operand.Temp cursor ? spreadTables.GetValueOrDefault(cursor.Id) : null;
                var value = snapshot ?? Value(part.Value);
                IrExpression items;
                if (part.Kind == PartKind.Spread) items = Collect(IterationSource(part.Value, value), type);
                else
                {
                    // spec: TS-ARRAY-012(1). Batch adjacent values already
                    // evaluated by HIL. Never cross a spread or a binding read.
                    List<IrExpression> batch = [Item(value)];
                    while (i + 1 < op.Parts.Count && op.Parts[i + 1] is { Kind: PartKind.Item, Value: var next } &&
                        Ready(next))
                    {
                        batch.Add(Value(next));
                        ++i;
                    }
                    items = ArrayOf(element, [.. batch]);
                }
                // spec: TS-ARRAY-012(1). A private first batch can
                // become the result. Never append into a source array.
                if (first && (part.Kind == PartKind.Item || snapshot != null || owner.TableOf(value.Type) != null ||
                    privateCopies.Contains(part.Value)))
                    body.Add(Set(result, items));
                else
                {
                    if (first) body.Add(Set(result, ArrayOf(element)));
                    body.Add(Do(new IrExpression.ArrayAppend(Get(result), items)));
                }
                first = false;
            }
            return Get(result);

            bool Ready(Operand item) => item switch
            {
                Operand.Constant { Kinds: Kinds.Number } => element == IrType.Number,
                Operand.Constant { Kinds: Kinds.Boolean } => element == IrType.Boolean,
                Operand.Temp t when !qualified.ContainsKey(t.Id) && !deferred.ContainsKey(t.Id) =>
                    results.TryGetValue(t.Id, out var saved) && saved.Type == element &&
                    saved is IrExpression.Local or IrExpression.Number or IrExpression.Boolean,
                _ => false,
            };
        }

        private readonly HashSet<Operand> privateCopies = [];

        // spec: VM-LAYOUT-011(5), CMP-HIL-005(3). A join of an array
        // parameter and a fallback can have only the object carrier.
        // Test the actual array and expose its items for reads only.
        private IrExpression IterationSource(Operand operand, IrExpression value) =>
            MappedHandle(operand) is { } map ? NativeIteration(map, value) :
            value.Type.Kind == IrTypeKind.Object && operand.TypeOf.Only(Kinds.Array)
                ? Fit(value, IrType.ArrayOf(Any), readsOnly: true) : value;

        private void Items(Op op)
        {
            var table = op.Operands[0] is Operand.Temp cursor ? spreadTables.GetValueOrDefault(cursor.Id) : null;
            var list = table ?? IterationSource(op.Operands[0], Receiver(op.Operands[0]));
            var fresh = table != null || owner.TableOf(list.Type) != null;
            if (table != null) list = Collect(list, TypeOf(op.Result!.Type));
            // spec: TS-REGEXP-004(11). A pattern asks for one group at a time.
            if (owner.IsRegex(list.Type, true) && op.Item is { } match)
            {
                results[match.Id] = list;
                Steps(op.Regions[0].Body);
                return;
            }
            if (owner.IsRegex(list.Type, true)) list = Texts(list);
            if (!list.Type.IsArray && op.Result is { } spread) list = Collect(list, TypeOf(spread.Type));
            if (!list.Type.IsArray && op.Item is not null) { BindIterator(op, list); return; }
            if (op.Item is { } item)
            {
                results[item.Id] = list;
                // spec: CMP-HIL-005(9). A tuple may already use
                // object slots. Track the domain of each supplied value,
                // independently of whether its array needed widening.
                if (op.Operands[0] is Operand.Temp array &&
                    owner.StepsOf(function).FirstOrDefault(s => s.Result == array) is { Kind: OpKind.Array } literal &&
                    literal.Parts.All(p => p.Kind == PartKind.Item) && literal.Parts.Any(p => savedDomains.ContainsKey(p.Value)) &&
                    StaysHere(literal))
                    snapshotItems[item] = literal;
                Steps(op.Regions[0].Body);
            }
            else
            {
                var snapshot = Local("snapshot", list.Type);
                body.Add(Set(snapshot, fresh ? list : owner.library.ArrayCopy(list)));
                results[op.Result!.Id] = Get(snapshot);
                if (owner.Consumers(function, op.Result) is
                    [{ Kind: OpKind.Array } literal] && literal.Parts.Count(p => p.Value == op.Result) == 1)
                    privateCopies.Add(op.Result);
            }
        }

        private readonly Dictionary<Operand, Op> snapshotItems = [];

        // spec: CMP-HIL-005(6)
        private void AtKey(Op op)
        {
            var list = Receiver(op.Operands[0]);
            // spec: CMP-HIL-005(1). The program tests this item for
            // absence, so its local must be able to hold undefined.
            if (op is { Kind: OpKind.ReadAt, Detail: "or absent", Result: { } tested } && owner.Consumers(function, tested).Any(use =>
                use is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } local } &&
                !IsKept(local) && !owner.forward.Contains(local) && !BindingStorage(local).IsNullable))
                localValues.Add(tested);
            if (ByteUnionRead(op, list)) return;
            // spec: TS-LIBRARY-010(4). The key can be parenthesized.
            if (op.Kind == OpKind.ReadAt && op.Operands[1] is Operand.Constant { Kinds: Kinds.String } keyName &&
                Value(keyName) is IrExpression.String text && ReadLibraryObject(op, list, text.Text)) return;
            if (list.Type.Kind == IrTypeKind.Function ||
                list.Type.Kind == IrTypeKind.Object && op.Operands[0].TypeOf.Shape?.Value.Arms.Contains(Caldril.Shapes.Ty.Function) == true)
            {
                StaticKey(op, list);
                return;
            }
            if (owner.ByteKind(list.Type) is { } view)
            {
                ByteAtKey(op, list, view);
                return;
            }
            if (list.Type == IrType.String && op.Kind == OpKind.ReadAt)
            {
                var at = Value(op.Operands[1]);
                // spec: CMP-HIL-005(1). After a test for undefined the
                // checker can narrow this read to never. A following ??
                // still has to see the missing unit before choosing a side.
                var optional = op.Detail == "or absent" || op.Result is { } unit &&
                    owner.Consumers(function, unit).Any(s => s.Kind is OpKind.Missing or OpKind.Absent && s.Operands[0] == unit);
                Gives(op, optional ? owner.library.UnitAtOrAbsent(list, at, false) : TextOperation("index", list, at));
                return;
            }
            if (owner.IsRegex(list.Type, true))
            {
                CaptureAtKey(op, list);
                return;
            }
            if (owner.TableOf(list.Type) is { } table)
            {
                // A collection's entries are not its properties. Only a
                // dictionary may use the backing table for a keyed read.
                if (op.Operands[0].TypeOf.Shape?.Value.Arms.Any(static arm => arm is Hil.HilShapes.Builtin) == true)
                    throw new NotYetException("a computed property of a collection");
                DictionaryAccess(op, list, table, TextOf(Value(op.Operands[1])));
                return;
            }
            if (owner.IsIndices(list.Type)) list = IndexPairs(list);
            // spec: TS-ARRAY-015(7). A captured array may have lost
            // its view. Prove writable slots before replacing an item.
            if (list.Type.Kind == IrTypeKind.Object && op.Kind == OpKind.WriteAt &&
                op.Relies.HasFlag(Relies.NoHoles) && op.Operands[1].TypeOf.Only(Kinds.Number))
                list = Fit(list, IrType.ArrayOf(Any));
            if (list.Type.Kind is IrTypeKind.Shape or IrTypeKind.Object ||
                list.Type.Kind == IrTypeKind.Class && (owner.slots.ContainsKey(list.Type.Index) || owner.classes[list.Type.Index].IsLiteral))
            {
                KeyAccess(op, list, op.Operands[1] is Operand.MemberKey keyPart ? SavedKey(keyPart) : PropertyKey(Value(op.Operands[1])));
                return;
            }
            if (!list.Type.IsArray) throw new NotYetException($"a key of a {list.Type.Kind}");
            if (op.Operands[1] is Operand.Constant { Text: var rest } && rest.EndsWith("...", StringComparison.Ordinal))
            {
                // spec: TS-PATTERN-005(2). Rest owns its new array.
                var from = Num(int.Parse(rest.AsSpan(0, rest.Length - 3), System.Globalization.CultureInfo.InvariantCulture));
                var tailType = StorageOf(op);
                // spec: TS-PATTERN-005(2). An immediately nested
                // pattern reads each row in its original storage.
                if (tailType.IsArray && tailType.ElementType().IsArray && list.Type.ElementType() == Any &&
                    op.Result is { } tailValue && owner.Consumers(function, tailValue)
                        .ToArray() is [{ Kind: OpKind.Items }])
                {
                    Gives(op, owner.library.ArraySlice(list, from, Length(list)), keepStorage: true);
                    return;
                }
                // A raw slice would keep the source layout, even when
                // the tail can be extended with wider elements.
                Gives(op, list.Type.ElementType().Kind is IrTypeKind.Object or IrTypeKind.Class && tailType.IsArray
                    ? owner.library.ArraySlice(list, from, Length(list), tailType, item => tailType.ElementType().IsShape
                        ? owner.Project(item, tailType.ElementType(), here)
                        : RuntimeLibrary.NarrowElement(item, tailType.ElementType()))
                    : owner.library.ArraySlice(list, from, Length(list)));
                return;
            }
            // spec: TS-ARRAY-015(1). A module or captured binding
            // can require a presence check of its own. Read it once,
            // then use that same array for the bounds and the access.
            if (list is not IrExpression.Local)
            {
                var saved = Local("indexed", list.Type);
                body.Add(Set(saved, list));
                list = Get(saved);
            }
            var key = Value(op.Operands[1]);
            if (key.Type != IrType.Number) throw new NotYetException("an array with a nonnumeric key");
            var valid = And(Ge(key, Num(0)), Eq(Trunc(key), key));
            if (op.Kind == OpKind.WriteAt)
            {
                var value = Fit(Value(op.Operands[2]), list.Type.ElementType());
                body.Add(IrCode.If(Not(And(valid, Le(key, Length(list)))), new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: NoHoles")));
                WriteIndex(list, key, value);
                JsonWritten(list, key);
                return;
            }
            var within = And(valid, Lt(key, Length(list)));
            var read = At(list, key);
            // spec: CMP-HIL-005(3,9). Only an in-range item of the
            // immediate, unshared initializer has this provenance.
            if (op.Result is { } copy && snapshotItems.TryGetValue(op.Operands[0], out var original) &&
                key is IrExpression.Number { Value: var position } && position >= 0 &&
                position < original.Parts.Count && position == (int)position &&
                savedDomains.TryGetValue(original.Parts[(int)position].Value, out var domain) &&
                domain.Only(Kinds.Primitive) && PrivateSnapshot(copy) && op.Relies == Relies.None)
            {
                savedDomains[copy] = domain;
                Gives(op, read, keepStorage: true);
                return;
            }
            var place = StorageOf(op);
            var required = RequiresItem(op);
            // spec: CMP-HIL-005(1,3). Preserve absence through the
            // binding as well as the read in the Items region.
            if (!required && op.Relies == Relies.InRange && !op.Result!.Type.IsOpen)
            {
                localValues.Add(op.Result);
                if (!place.IsNullable) place = place.IsReference ? place.OrNull() : Any;
            }
            if (!place.IsNullable || required || op.Relies.HasFlag(Relies.Unchanged))
            {
                body.Add(IrCode.If(Not(within), new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: InRange")));
                Gives(op, read);
                return;
            }
            // spec: TS-ARRAY-015(1). In strict equality against a
            // numeric literal, absence and NaN both compare unequal.
            // No other observer may see this temporary.
            if (read.Type == IrType.Number && op.Result is { } item &&
                owner.Consumers(function, item) is
                    [{ Kind: OpKind.Same, Name: "===" or "!==", Operands: [var a, var b] }] &&
                (a == item ? b : a) is Operand.Constant { Kinds: Kinds.Number })
            {
                var number = Local("candidate", IrType.Number);
                compareItems.Add(number);
                body.Add(Set(number, Cond(within, read, Num(double.NaN))));
                results[item.Id] = Get(number);
                return;
            }
            var result = Local("item", place);
            body.Add(Set(result, Cond(within, Fit(read, place), new IrExpression.Null(place))));
            results[op.Result!.Id] = Get(result);
        }

        // An assignment at the end grows the same array, so its other names see the new item too.
        private void WriteIndex(IrExpression list, IrExpression key, IrExpression value) =>
            body.Add(IfElse(Eq(key, Length(list)),
                [Do(new IrExpression.ArrayAppend(list, ArrayOf(list.Type.ElementType(), value)))], [Store(list, key, value)]));

        // spec: TS-ARRAY-004(5). A generic item may itself be an
        // array. Flatten one level and read it at its actual layout.
        private IrExpression.Let ConcatPart(IrExpression arg, IrType array)
        {
            var item = Local("part", Any);
            var read = Fit(Get(item), array, readsOnly: true);
            return new IrExpression.Let(item, Fit(arg, Any),
                Cond(ArrayTest(Get(item)), read, ArrayOf(Any, Get(item))));
        }

        // spec: TS-ARRAY-015(7). A `number[] | string[]` is reversed in the storage it has. Nothing goes from one list to the other.
        private IrExpression? ReverseEither(Op op, IrExpression list)
        {
            if (list.Type is not { Kind: IrTypeKind.Object, IsNullable: false } || op.Operands[0].TypeOf.Shape?.Value is not { } shape ||
                !shape.Arms.All(static arm => arm is Caldril.Shapes.Sequence)) return null;
            var types = shape.Arms.Select(arm => owner.TypeOf(arm).NonNull()).Append(IrType.ArrayOf(Any)).Distinct().ToArray();
            if (!types.All(static type => type.IsArray)) return null;
            var held = Local("list", list.Type);
            body.Add(Set(held, list));
            IrStatement next = new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected an array");
            foreach (var type in types.Reverse())
            {
                var typed = new IrExpression.Narrow(Get(held), type);
                next = IfElse(new IrExpression.HasType(Get(held), type), [Do(MoveHoles("reverse", typed, owner.library.ArrayReverse(typed)))], [next]);
            }
            body.Add(next);
            return Get(held);
        }

        private bool SortsAsText(Caldril.Shapes.Ty item) =>
            item.Arms.All(arm => arm == Caldril.Shapes.Ty.Never || owner.TypeOf(arm) is
                { IsNullable: false, Kind: IrTypeKind.String or IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.BigInt });

        // Unlike a string search, an array search starts at zero
        // for explicit undefined. Only omission starts at the end.
        private IrExpression LastSearchStart(IrExpression[] args, IrExpression end) =>
            args.Length < 2 ? Sub(end, Num(1)) : OptionalArgument(args, 1, Num(0));

        private IrExpression Separator(IrExpression[] args) => args.Length == 0 ? Text(",") :
            Cond(Missing(args[0]), Text(","), TextOf(args[0]));

        private IrExpression ArrayCall(Op op, string name)
        {
            if (name == "join" && op.Operands is [Operand.Temp strings] && joining.Remove(strings.Id, out var length))
            {
                var separator = Separator(Arguments(op));
                return owner.library.UnitRepeat(separator, Cond(Gt(Get(length), Num(1)), Sub(Get(length), Num(1)), Num(0)));
            }
            if (name == "fill" && op.Operands is [Operand.Temp array] && filling.Remove(array.Id, out var pending))
                return new IrExpression.NewArray(pending.Type, Get(pending.Length), Fit(Arguments(op)[0], pending.Type.ElementType()));
            if (op.Operands.Count != 1) throw new NotYetException("a static array operation");
            var list = Receiver(op.Operands[0]);
            if (owner.IsIndices(list.Type)) list = IndexPairs(list);
            if (owner.IsRegex(list.Type, true))
            {
                // spec: TS-REGEXP-004(9)
                if (name == "slice")
                {
                    var bounds = Arguments(op);
                    return CaptureSlice(list, OptionalArgument(bounds, 0, Num(0)),
                        OptionalArgument(bounds, 1, RegexCall("count", IrType.Number, list)));
                }
                if (name == "at") return RegexCall("captureAt", IrType.String.OrNull(), list,
                    Arguments(op) is [var position, ..] ? Fit(position, IrType.Number) : Num(0));
                if (name is "join" or "toString") return RegexCall("joined", IrType.String, list,
                    Arguments(op) is [var by, ..] && by is not IrExpression.Null ? TextOf(by) : Text(","));
                list = Texts(list);
            }
            // spec: TS-ARRAY-015(7). Check the actual array and keep its identity.
            // A write must have exact storage. A read can use the common item view.
            if (list.Type.Kind == IrTypeKind.Object)
            {
                if (ReadsArrayMethod(op, op.Operands[0]))
                    list = Fit(list, IrType.ArrayOf(Any), readsOnly: true);
                else if (TypeOf(op.Operands[0].TypeOf) is { IsArray: true } expected)
                    list = Fit(list, expected.NonNull());
                else if (name is "push" or "unshift" && AssignedList(op.Operands[0]) is { } assigned)
                    list = Fit(list, assigned);
            }
            if (!list.Type.IsArray && name == "reverse" && ReverseEither(op, list) is { } reversed) return reversed;
            if (!list.Type.IsArray) throw new NotYetException("an array operation on a different receiver");
            var lib = owner.library;
            var element = list.Type.ElementType();
            if (name is "push" or "unshift")
            {
                var items = Gather(op, list.Type);
                return name == "push" ? new IrExpression.ArrayAppend(list, items) : MoveHoles(name, list, lib.ArrayUnshift(list, items));
            }
            if (op.Parts.Any(p => p.Kind == PartKind.Spread))
            {
                if (name is "splice" or "toSpliced") return SpreadSplice(op, list, name == "toSpliced");
                if (name == "concat" && op.Parts.All(p => TypeOf(p.Value.TypeOf) ==
                    (p.Kind == PartKind.Spread ? IrType.ArrayOf(list.Type) : list.Type)))
                {
                    var parts = Gather(op, IrType.ArrayOf(list.Type));
                    body.Add(Do(lib.ArrayUnshift(parts, ArrayOf(list.Type, list))));
                    return lib.ArrayConcat(parts);
                }
            }
            var args = Arguments(op);
            IrExpression Arg(int i, IrExpression fallback) => OptionalArgument(args, i, fallback);
            IrExpression Items(int start) => ArrayOf(element, [.. args.Skip(start).Select(a => Fit(a, element))]);
            // spec: TS-ARRAY-001(8). The initial record and each
            // callback result can have different concrete layouts.
            if (name is "reduce" or "reduceRight" && args.Length == 2 &&
                op.Result is { } fold && TypeOf(fold.Type) is var accumulator &&
                (args[1].Type.Kind == IrTypeKind.Class && accumulator.IsShape ||
                 accumulator.Kind == IrTypeKind.Object && (accumulator.IsNullable || !args[1].Type.IsNullable)))
                args[1] = Fit(args[1], accumulator);
            // spec: TS-ARRAY-001(8). An initial handler may return
            // a more specific task than the handlers the reducer builds.
            // Carry them all through the fold's callable signature.
            if (name is "reduce" or "reduceRight" && args.Length == 2 &&
                args[1].Type.Kind == IrTypeKind.Function && op.Result is { } reduced &&
                TypeOf(reduced.Type) is { Kind: IrTypeKind.Function } handler && CallableAs(args[1].Type, handler))
                args[1] = Fit(args[1], handler);
            // spec: TS-ARRAY-001(8). Keep T[] in the caller's view, including U[] from map<U>.
            IrType Output(bool filter = false) => filter ? TypeOf(op.Result!.Type) : StorageOf(op);
            RuntimeLibrary.Callback Callback()
            {
                if (args.Length == 0 || args[0].Type.Kind != IrTypeKind.Function) throw new NotYetException("an array callback without a signature");
                var signature = owner.signatures[args[0].Type.Index];
                var predicate = name is "some" or "every" or "filter" or "find" or "findIndex" or "findLast" or "findLastIndex";
                IrType[] offered = name switch
                {
                    "sort" or "toSorted" => [element, element],
                    "reduce" or "reduceRight" => [args.Length > 1 ? args[1].Type : element, element, IrType.Number, list.Type],
                    _ => [element, IrType.Number, list.Type],
                };
                var result = predicate ? IrType.Boolean : name == "map" ? Output().ElementType() :
                    name is "reduce" or "reduceRight" ? offered[0] : signature.Result;
                var receiver = name is "reduce" or "reduceRight" or "sort" or "toSorted" ? null : args.ElementAtOrDefault(1);
                return ArrayCallback(args[0], offered, result, predicate, receiver,
                    op.Parts is [{ Value: Operand.Code code }, ..] ? code.Function : null,
                    receiver != null && owner.TableOf(receiver.Type) is { IsWeak: false } table &&
                    op.Parts[0].Value is Operand.Temp method &&
                    owner.StepsOf(function).FirstOrDefault(step => step.Result == method) is
                        { Kind: OpKind.Read, Name: "get" or "has", Operands: [var source] } read &&
                    source.TypeOf.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Map" or "ReadonlyMap" or "Set" or "ReadonlySet" }] &&
                    owner.TableOf(TypeOf(source.TypeOf))?.Type == table.Type ? read : null);
            }
            // spec: TS-ARRAY-001(8). Adapt once, before translating the helper's slots.
            IrExpression Visit(Func<RuntimeLibrary, IrExpression, RuntimeLibrary.Callback, IrType, IrExpression> build,
                IrType output = default)
            {
                var callback = Callback();
                return build(lib, list, callback, output);
            }
            // spec: TSD-045. An omitted or undefined comparator
            // selects text order. A present callback is checked once.
            if (name is "sort" or "toSorted" && args.Length <= 1 &&
                (element == IrType.String || element == IrType.Number || element == IrType.Boolean || element == IrType.BigInt ||
                 element.Kind == IrTypeKind.Object && op.Operands[0].TypeOf.Shape?.Value.Arms
                     .Where(t => t != Caldril.Shapes.Ty.Null && t != Caldril.Shapes.Ty.Undefined).ToArray()
                     is [Caldril.Shapes.Sequence { Item: var item }] && SortsAsText(item)))
            {
                // spec: INTRINSIC-STRING-024(1)
                IrExpression Sorted(IrExpression mutation) => name == "sort" ? MoveHoles(name, list, mutation) : mutation;
                IrExpression DefaultOrder() => Sorted(lib.ArraySortStrings(list, name == "toSorted", value => TextOf(value)));
                if (args.Length == 0 || args[0] is IrExpression.Null { Which: IrAbsence.Undefined }) return DefaultOrder();
                if (args[0].Type is { Kind: IrTypeKind.Function, IsNullable: true } comparator)
                {
                    var saved = Local("comparator", comparator);
                    body.Add(Set(saved, args[0]));
                    args[0] = Fit(Get(saved), comparator.NonNull());
                    return Cond(Missing(Get(saved)), DefaultOrder(), Sorted(lib.SortWithComparator(list, Callback(), name == "toSorted")));
                }
            }
            var end = Length(list);
            return name switch
            {
                "[iterator]" => Cursor(op, list, "values"),
                "keys" or "values" or "entries" => Cursor(op, list, name),
                // spec: TS-ARRAY-004(5)
                // Fresh copies can take the receiver's element type. Keep
                // open views at their original storage.
                "concat" when element == Any => lib.ArrayConcat(ArrayOf(list.Type,
                    [list, .. args.Select(a => ConcatPart(a, list.Type))])),
                "concat" when args.All(a => a.Type == list.Type || a.Type.IsArray && !a.Type.IsNullable ||
                    element.IsShape && a.Type.Kind is IrTypeKind.Class or IrTypeKind.Shape ||
                    a.Type == element && !element.IsArray && element.Kind != IrTypeKind.Object ||
                    element == IrType.Object && a.Type.Kind is IrTypeKind.String or IrTypeKind.Boolean or IrTypeKind.Number or IrTypeKind.BigInt)
                    => lib.ArrayConcat(ArrayOf(list.Type, [list, .. args.Select(a => a.Type.IsArray ?
                        Collect(a, list.Type) : ArrayOf(element, Fit(a, element)))])),
                "map" or "forEach" or "some" or "every" or "filter" when element == Any && owner.MayRevive =>
                    VisitPresent(op, list, Callback(), name),
                "map" => Visit(static (library, array, callback, _) => library.ArrayMap(array, callback)),
                "flatMap" => FlatMap(list, Callback(), TypeOf(op.Result!.Type)),
                "forEach" => Visit(static (library, array, callback, _) => library.ArrayForEach(array, callback)),
                // spec: VM-LOAD-016(1). A predicate can select a
                // record type that the source union did not need. It can
                // also narrow a member of a record or class. Keep the
                // object itself and check the narrower view of it.
                "filter" when element.Kind is IrTypeKind.Object or IrTypeKind.Shape or IrTypeKind.Class &&
                    TypeOf(op.Result!.Type) is { IsArray: true } selected && selected.ElementType().IsShape &&
                    selected.ElementType() != element
                    => lib.ArrayFilter(list, Callback(), selected, element,
                        item => owner.Project(Fit(item, Any), selected.ElementType(), here)),
                "filter" => Visit(static (library, array, callback, output) => library.ArrayFilter(array, callback, output), Output(filter: true)),
                "some" => Visit(static (library, array, callback, _) => library.ArraySome(array, callback)),
                "every" => Visit(static (library, array, callback, _) => library.ArrayEvery(array, callback)),
                "find" or "findLast" => lib.ArrayFind(list, Callback(), name == "findLast", Presence.OrAbsent),
                "findIndex" or "findLastIndex" => lib.ArrayFindIndex(list, Callback(), name == "findLastIndex"),
                "sort" when args.Length == 1 => MoveHoles(name, list, lib.SortWithComparator(list, Callback())),
                "toSorted" when args.Length == 1 => lib.SortWithComparator(list, Callback(), true),
                "reduce" or "reduceRight" when args.Length == 1 => lib.ArrayReduce(list, Callback(), name == "reduceRight"),
                "reduce" or "reduceRight" when args.Length == 2 => lib.ArrayReduce(list, Callback(), args[1], name == "reduceRight"),
                "shift" => MoveHoles(name, list, lib.ArrayShift(list, Presence.OrAbsent)),
                "pop" => MoveHoles(name, list, lib.ArrayPop(list, Presence.OrAbsent)),
                "at" => RelativeRead(list, Arg(0, Num(0))),
                "join" or "toString" => JoinValues(list, name == "toString" ? Text(",") : Separator(args)),
                "flat" when args.Length == 0 || args[0].Type == IrType.Number => Flat(list, args, TypeOf(op.Result!.Type)),
                // spec: TS-ARRAY-004(5). A slice of a read view owns
                // its slots. Check each new member against the result type.
                "slice" when element == Any && owner.MayRevive && StorageOf(op) == list.Type =>
                    SlicePresent(list, Arg(0, Num(0)), Arg(1, end)),
                "slice" when element.Kind == IrTypeKind.Object &&
                    StorageOf(op) is { IsArray: true, IsNullable: false } copy && copy.ElementType().IsShape
                    => lib.ArraySlice(list, Arg(0, Num(0)), Arg(1, end), copy,
                        item => owner.Project(item, copy.ElementType(), here)),
                // A slice is writable even when the input is a read view.
                // Copy through the view so the new slots accept its full type.
                "slice" when element.Kind is IrTypeKind.Object or IrTypeKind.Class =>
                    lib.ArraySlice(list, Arg(0, Num(0)), Arg(1, end), list.Type, static item => item),
                "slice" => lib.ArraySlice(list, Arg(0, Num(0)), Arg(1, end)),
                "includes" when args.Length > 0 => lib.ArrayIncludes(list, Fit(args[0], element), Arg(1, Num(0))),
                "indexOf" or "lastIndexOf" when element == Any && owner.MayRevive && args.Length > 0 =>
                    SearchPresent(list, Fit(args[0], Any), name == "indexOf" ? Arg(1, Num(0)) : LastSearchStart(args, end), name == "lastIndexOf"),
                "indexOf" when args.Length > 0 => lib.ArrayIndexOf(list, Fit(args[0], element), Arg(1, Num(0))),
                "lastIndexOf" when args.Length > 0 => lib.ArrayLastIndexOf(list, Fit(args[0], element), LastSearchStart(args, end)),
                "reverse" => MoveHoles(name, list, lib.ArrayReverse(list)),
                "toReversed" => lib.ArrayReverse(list, true),
                "fill" when args.Length > 0 => MoveHoles(name, list, lib.ArrayFill(list, Fit(args[0], element),
                    Arg(1, Num(0)), Arg(2, end)), Arg(1, Num(0)), Arg(2, end)),
                "copyWithin" when args.Length >= 2 => MoveHoles(name, list, lib.ArrayCopyWithin(list, args[0], args[1],
                    Arg(2, end)), args[1], Arg(2, end), args[0]),
                "with" when args.Length == 2 => ReplaceAt(list, args[0], args[1]),
                "splice" => MoveHoles(name, list, lib.ArraySplice(list, Arg(0, Num(0)),
                    args.Length == 1 ? end : Arg(1, Num(0)), Items(2)), Arg(0, Num(0))),
                "toSpliced" => lib.ArraySplice(list, Arg(0, Num(0)), args.Length == 1 ? end : Arg(1, Num(0)), Items(2), true),
                _ => throw new NotYetException($"Array.{name}"),
            };
        }
    }
}
