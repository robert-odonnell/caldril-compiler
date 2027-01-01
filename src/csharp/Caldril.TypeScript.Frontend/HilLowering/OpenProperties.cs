using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<KeyAction, (int Body, Place Site)> propertyReaders = [];

    private readonly Dictionary<string, (int Body, Place Site)> namedReaders = [];

    // spec: TS-ASSIGN-024(57), TS-RECORD-004(14)
    // A generic body can run with any closed dictionary. Build the
    // readers after the callers have supplied all the value layouts.
    private void PropertyReaders()
    {
        foreach (var (name, (id, at)) in namedReaders)
            functions[id] = new FunctionLowering(this, program.Modules[0].Start).NamedReader(name, at);
        foreach (var (action, (id, site)) in propertyReaders)
            functions[id] = new FunctionLowering(this, program.Modules[0].Start).Properties(action, site);
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression OpenProperty(KeyAction action, IrExpression source, IrExpression? key, IrExpression? input = null, bool dataOnly = false)
        {
            owner.RequestKey(action, key, dataOnly: dataOnly);
            owner.KeySlot(action, here, out _);
            if (!owner.propertyReaders.TryGetValue(action, out var reader))
                owner.propertyReaders.Add(action, reader = (owner.Reserve(), here));
            if (action == KeyAction.Read && key is IrExpression.String text)
            {
                if (!owner.namedReaders.TryGetValue(text.Text, out var named))
                    owner.namedReaders.Add(text.Text, named = (owner.Reserve(), here));
                return IrCode.Call(named.Body, Any, Fit(source, Any));
            }
            if (action == KeyAction.Write)
                return IrCode.Call(reader.Body, IrType.Boolean, Fit(source, Any), key!, Fit(input!, Any));
            if (key is null) return IrCode.Call(reader.Body, IrType.ArrayOf(IrType.String), Fit(source, Any));
            return IrCode.Call(reader.Body, action is KeyAction.Has or KeyAction.Own ? IrType.Boolean : Any, Fit(source, Any), key);
        }

        // spec: TS-ASSIGN-024(10). A literal has no subclasses. Test
        // the actual layout on each read and keep the open lookup for
        // other layouts, accessors, absent fields and copied keys.
        internal IrFunction NamedReader(string name, Place site)
        {
            here = site;
            var source = Get(Local("object", Any));
            foreach (var id in owner.literals)
            {
                var fields = owner.classes[id].Fields;
                var target = new IrExpression.Narrow(source, IrType.Of(id));
                for (var i = 0; i < fields.Length; ++i)
                {
                    var field = fields[i];
                    if (field.Name == name && owner.TextField(id, i, field))
                    {
                        if (field.AssignedFlag == null && !owner.spaceLayouts.ContainsKey(id) && !MayCall(target, field) &&
                            !owner.autoFields.Contains((id, i)) && !owner.liveFields.ContainsKey((id, i)))
                            body.Add(IrCode.If(new IrExpression.HasType(source, target.Type), Return(Fit(new IrExpression.GetField(target, i, field.Type), Any))));
                        break;
                    }
                    if (field.AssignedFlag != null) ++i;
                }
                if (body.Count == 3) break;
            }
            body.Add(Return(IrCode.Call(owner.propertyReaders[KeyAction.Read].Body, Any, source, Text(name))));
            return new("<>read" + owner.namedReaders[name].Body, IrFunctionKind.Free, null, 1, [.. locals], Any, [.. body]);
        }

        internal IrFunction Properties(KeyAction action, Place site)
        {
            here = site;
            var source = Get(Local("object", Any));
            var key = action == KeyAction.Keys ? null : Get(Local("name", IrType.String));
            var slot = owner.KeySlot(action, here, out var shape).Slots[0];
            var result = key == null ? IrType.ArrayOf(IrType.String) : slot.Result;
            var receiver = new IrExpression.Narrow(source, shape) { NullMessage = $"{site}: expected an object with named properties" };
            if (action == KeyAction.Write) return PropertyWriter(source, key!, receiver, site);
            if (Operation(action) != LayoutAccess.None)
                body.Add(IrCode.If(Supports(action, source), Return(Lookup(action, source, key!))));
            var read = new IrExpression.ShapeCall(receiver, slot.Member, key is null ? [] : [Fit(key, Any)], slot.Result);
            if (action == KeyAction.Read)
                body.Add(IrCode.If(new IrExpression.HasType(source, shape), Return(read)));
            var namesNeeded = owner.RequestedKeys(action);
            List<IrExpression> misses = [];
            void ReturnMiss()
            {
                if (misses.Count == 0) return;
                IrExpression missing = action == KeyAction.Read ? new IrExpression.Null(Any) : False;
                foreach (var group in misses.Chunk(32))
                    body.Add(IrCode.If(group.Aggregate(Or), Return(missing)));
                misses.Clear();
            }
            foreach (var ((id, view), slotInfo) in owner.keySlots)
                if (view == shape.Index && slotInfo.Slot == null && owner.classes[id].Access == LayoutAccess.None)
                    misses.Add(new IrExpression.HasType(source, IrType.Of(id)));
            ReturnMiss();
            BuiltinKeys(action, source, key, shape);
            var array = Intrinsic(IntrinsicId.IsArray, IrType.Boolean, source);
            var text = Is(source, IrTypeOfKind.String);
            if (key is null)
            {
                // spec: TS-PATTERN-004(4). Built-in state is not enumerable.
                // A user subclass has its own key reader for added fields.
                var empty = Return(ArrayOf(IrType.String));
                if (owner.tasks) body.Add(IrCode.If(new IrExpression.HasType(source, IrType.TaskOf(IrType.Void)), empty));
                if (owner.errors.TryGetValue("Error", out var error))
                    body.Add(IrCode.If(And(new IrExpression.InstanceOf(source, error), Not(new IrExpression.HasType(source, shape))), empty));
                foreach (var type in new[] { owner.iterator, owner.asyncIterator, owner.weakReference, owner.date })
                    if (type is { } known) body.Add(IrCode.If(new IrExpression.HasType(source, known), empty));
                if (owner.patterns.TryGetValue(false, out var pattern))
                    body.Add(IrCode.If(new IrExpression.HasType(source, IrType.Of(pattern)), empty));
                var count = Local("length", IrType.Number);
                var keys = Local("keys", result);
                var i = Local("i", IrType.Number);
                var size = Cond(text, TextOperation("length", Fit(source, IrType.String)), Length(Fit(source, IrType.Object)));
                var indexed = Or(text, array);
                foreach (var (kind, type) in owner.byteTypes)
                {
                    var holds = new IrExpression.HasType(source, type);
                    if (!kind.IsTypedArray()) { body.Add(IrCode.If(holds, empty)); continue; }
                    indexed = Or(indexed, holds);
                    size = Cond(holds, ByteSize(new IrExpression.Narrow(source, type)), size);
                }
                body.Add(IrCode.If(indexed, Set(count, size), Set(keys, ArrayOf(IrType.String)), Set(i, Num(0)),
                    While(Lt(Get(i), Get(count)),
                        IrCode.If(Or(Not(array), JsonPresent(source, Get(i))),
                            Do(new IrExpression.ArrayAppend(Get(keys), ArrayOf(IrType.String, NumberText(Get(i)))))),
                        Set(i, Add(Get(i), Num(1)))), Return(Get(keys))));
                body.Add(IrCode.If(Or(Is(source, IrTypeOfKind.Boolean), Is(source, IrTypeOfKind.Number)), Return(ArrayOf(IrType.String))));
            }
            else
            {
                foreach (var (kind, type) in owner.byteTypes)
                {
                    var view = new IrExpression.Narrow(source, type);
                    // spec: TS-BYTES-006(8). These are getters on
                    // the prototype, not own enumerable keys.
                    if (action != KeyAction.Own && kind != ByteViewKind.ArrayBuffer)
                    {
                        foreach (var field in new[] { "byteLength", "byteOffset", "buffer" })
                        {
                            if (field == "buffer" && !owner.byteTypes.ContainsKey(ByteViewKind.ArrayBuffer)) continue;
                            body.Add(IrCode.If(And(new IrExpression.HasType(source, type), Eq(key, Text(field))),
                                Return(action == KeyAction.Read ? Fit(ByteMember(view, kind, field), Any) : True)));
                        }
                    }
                    if (!kind.IsTypedArray()) continue;
                    // spec: TS-PATTERN-015(1). A typed array can
                    // supply the length field of a structural union.
                    if (action != KeyAction.Own)
                        body.Add(IrCode.If(And(new IrExpression.HasType(source, type), Eq(key, Text("length"))),
                            Return(action == KeyAction.Read ? Fit(ByteSize(view), Any) : True)));
                    var index = Local("index", IrType.Number);
                    var i = Get(index);
                    var valid = And(And(Ge(i, Num(0)), Lt(i, ByteSize(view))), Eq(i, Trunc(i)));
                    IrExpression element = action == KeyAction.Read ?
                        Cond(valid, Fit(ByteRead(view, kind, i), Any), new IrExpression.Null(Any)) : valid;
                    body.Add(IrCode.If(new IrExpression.HasType(source, type),
                        Set(index, owner.library.ParseFloat(key, true)), IrCode.If(Eq(NumberText(i), key), Return(element))));
                }
                body.Add(IrCode.If(array, Return(IndexedProperty(action, Fit(source, IrType.Object), key, false))));
                // spec: TS-PATTERN-015(1). A checked index read
                // needs presence on the string arm of the union too.
                body.Add(IrCode.If(text, Return(IndexedProperty(action, Fit(source, IrType.String), key, true))));
            }
            for (int i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (owner.ContainsParameter(type) || owner.TableOf(type) is not { } table) continue;
                var map = new IrExpression.Narrow(source, type);
                var dictionary = table.IsMap && !table.IsWeak && table.Key == IrType.String;
                if (action == KeyAction.Keys)
                {
                    body.Add(IrCode.If(new IrExpression.HasType(source, type),
                        Return(dictionary ? TableKeys(table, map) : ArrayOf(IrType.String))));
                    continue;
                }
                if (action == KeyAction.Has)
                {
                    body.Add(IrCode.If(new IrExpression.HasType(source, type), Return(CollectionHasKey(table, map, key!, namesNeeded))));
                    continue;
                }
                if (!dictionary) continue;
                var value = action switch
                {
                    KeyAction.Own => owner.library.CollectionHas(table, map, key!),
                    _ => Fit(owner.library.MapGet(table, map, key!, Presence.OrAbsent), Any),
                };
                body.Add(IrCode.If(new IrExpression.HasType(source, type),
                    IrCode.If(RuntimeLibrary.IsDictionary(map), Return(value))));
            }
            // spec: TS-OBJECT-011(3). Function objects have the
            // function and object prototypes even without a key table.
            if (action == KeyAction.Has)
                body.Add(IrCode.If(Is(source, IrTypeOfKind.Function),
                    Return(LibraryHas(key!, ["name", "length", "call", "bind", "apply", "toString",
                        "valueOf", "hasOwnProperty", "propertyIsEnumerable", "isPrototypeOf", "constructor"]))));
            body.Add(Return(Fit(read, result)));
            return new("<>property" + action, IrFunctionKind.Free, null, key is null ? 1 : 2, [.. locals], result, [.. body]);
        }
    }
}
