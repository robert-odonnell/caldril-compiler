using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ASSIGN-024(10)
    // A key can name a property hidden by a narrower view. Its actual
    // receiver knows which fields exist and how to read and write them.
    private static readonly string[] ObjectPrototype =
    [
        "constructor", "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable", "toLocaleString", "toString", "valueOf",
        "__proto__",
    ];

    private enum KeyAction { Has, Own, Read, Write, Keys, Symbols, Bind, Send }
    private readonly Dictionary<KeyAction, (int View, Place Site)> keyed = [];

    private IrShape KeySlot(KeyAction action, Place at, out IrType shape)
    {
        if (!keyed.TryGetValue(action, out var entry))
        {
            var name = "<>key" + action;
            keyed.Add(action, entry = (views.Count, at));
            views.Add(new(name, [IrShapeMember.Method(name, action is KeyAction.Keys or KeyAction.Symbols ? [] : action == KeyAction.Write ? [Any, Any] : [Any],
                action is KeyAction.Read or KeyAction.Keys or KeyAction.Symbols or KeyAction.Bind or KeyAction.Send ? Any : IrType.Boolean)]));
        }
        shape = IrType.ShapeOf(entry.View);
        return views[entry.View];
    }

    // spec: TS-TOKEN-006(11). Only text keys are immutable primitives.
    // Keep one string per spelling in this isolate's module state.
    private readonly Dictionary<string, int> keyTexts = [];

    private IrExpression KeyText(IrExpression name)
    {
        if (name is not IrExpression.String text) return name;
        if (!keyTexts.TryGetValue(text.Text, out var slot))
            keyTexts.Add(text.Text, slot = InitialField("<>text" + fields.Count, text));
        return new IrExpression.GetField(State, slot, IrType.String);
    }

    // spec: CMP-HIL-015(1). A computed read says nothing about the
    // names used for membership, or vice versa. Record the original
    // key before boxing it or saving it in a temporary.
    private readonly Dictionary<KeyAction, HashSet<string?>> requestedKeys = [];

    private readonly HashSet<KeyAction> directKeys = [];

    // A method is a value of its own, with all that it calls. Object.values, a copy and JSON read the own
    // properties, or leave functions out, and never see one. Only a name in the program, or a key it works
    // out itself, can read a method.
    private readonly HashSet<string> methodReads = new(StringComparer.Ordinal);
    private bool readsAnyMethod;

    private bool ReadsMethod(IrExpression name) =>
        readsAnyMethod || name is not IrExpression.String text || methodReads.Contains(text.Text);

    private void RequestKey(KeyAction action, IrExpression? key, bool direct = false, bool dataOnly = false)
    {
        if (action is not (KeyAction.Has or KeyAction.Own or KeyAction.Read)) return;
        if (action == KeyAction.Read && !readsAnyMethod)
            if (key is IrExpression.String text) keyRequestsChanged |= methodReads.Add(text.Text);
            else if (!dataOnly) readsAnyMethod = keyRequestsChanged = true;
        if (!requestedKeys.TryGetValue(action, out var names))
            requestedKeys.Add(action, names = new(StringComparer.Ordinal));
        if (direct && directKeys.Add(action)) keyRequestsChanged = true;
        if (!names.Contains(null) && names.Add((key as IrExpression.String)?.Text)) keyRequestsChanged = true;
    }

    private HashSet<string?>? RequestedKeys(KeyAction action) =>
        requestedKeys.TryGetValue(action, out var names) && !names.Contains(null) ? names : null;

    // A getter body can add more requests while the work list drains.
    // Revisit a specialized slot when its name set widens. A count of -1
    // means an unrestricted witness, which never needs revisiting. Below
    // that, all data can be read and only some of the methods.
    private bool keyRequestsChanged;
    private readonly Dictionary<(int Layout, int View), (int Count, int? Slot)> keySlots = [];

    private bool NeedsKeys() => keyRequestsChanged || keySlots.Count < keyed.Count * (literals.Count + indices.Count);

    private static LayoutAccess Operation(KeyAction action) => action switch
    {
        KeyAction.Read => LayoutAccess.Read,
        KeyAction.Own => LayoutAccess.Own,
        KeyAction.Has => LayoutAccess.Has,
        _ => LayoutAccess.None,
    };

    // spec: TS-TOKEN-006(11), TS-CLASS-029(4). A computed key,
    // side table or assignment guard requires the original witness.
    private bool DescribeLookup(int id, KeyAction action)
    {
        var operation = Operation(action);
        if (operation == LayoutAccess.None) return false;
        var layout = classes[id];
        // spec: VM-LAYOUT-004(5). Access alone creates a field table. A
        // fieldless subclass would have no table to carry that empty prefix.
        if (!layout.IsLiteral && layout.Fields.IsEmpty) return false;
        if (layout.Base != null || layout.IsRecord ||
            layout.TypeParameterCount != 0 || spaceLayouts.ContainsKey(id) || nonPublic.ContainsKey(id) ||
            orderedCopies.Contains(id) || openCopies.Contains(id) || literalKeys.ContainsKey(id) ||
            layout.IsLiteral && HasCopies || ErrorInstance(id) ||
            slots.TryGetValue(id, out var methods) && methods.Count != 0) return false;
        for (int i = 0; i < layout.Fields.Length; ++i)
        {
            var field = layout.Fields[i];
            if (field.Name.Length == 0 || field.AssignedFlag != null || !TextField(id, i, field) ||
                accessorNames.Contains(field.Name) || autoFields.Contains((id, i)) || liveFields.ContainsKey((id, i)) ||
                field.Type != IrType.Number && field.Type != IrType.Boolean && !field.Type.IsReference) return false;
        }
        if (action == KeyAction.Has) operation |= LayoutAccess.ObjectPrototype;
        // Field equality is still used to intern later literals.
        classes[id] = layout with { Access = layout.Access | operation };
        return true;
    }

    private void CompleteKeys()
    {
        keyRequestsChanged = false;
        foreach (var (action, (id, site)) in keyed.ToArray())
        {
            var names = RequestedKeys(action);
            int count = names?.Count ?? (action == KeyAction.Read && !readsAnyMethod ? -2 - methodReads.Count : -1);
            foreach (var index in literals.Concat(indices.Values).ToArray())
            {
                if (keySlots.TryGetValue((index, id), out var previous) &&
                    (previous.Count == -1 || previous.Count == count && (previous.Slot != null || !directKeys.Contains(action)))) continue;
                if (DescribeLookup(index, action))
                {
                    keySlots[(index, id)] = (-1, null);
                    continue;
                }
                var code = new FunctionLowering(this, program.Modules[0].Start);
                var reader = action switch
                {
                    KeyAction.Keys => code.KeyList(index, views[id]),
                    KeyAction.Symbols => code.SymbolList(index, views[id]),
                    KeyAction.Bind or KeyAction.Send => code.BindProtocol(index, views[id], site, action == KeyAction.Send),
                    _ => code.KeyMethod(index, views[id], action, site, names),
                };
                // Only private string lookups go through Properties. A
                // literal has no subclasses to shadow its missing answer.
                if (names != null && !directKeys.Contains(action) && classes[index].IsLiteral && EmptyReader(reader))
                {
                    keySlots[(index, id)] = (count, null);
                    continue;
                }
                var slot = previous.Slot ?? Reserve();
                functions[slot] = reader;
                keySlots[(index, id)] = (count, slot);
                if (previous.Slot == null) AttachEntry(index, id, slot);
            }
        }
    }

    private static bool EmptyReader(IrFunction reader) =>
        reader.Body is [IrStatement.Return { Value: IrExpression.Null or IrExpression.Boolean { Value: false } }];

    private sealed partial class FunctionLowering
    {
        private IrExpression PrototypeKey(IrExpression key, HashSet<string?>? names = null) =>
            ObjectPrototype.Where(name => names == null || names.Contains(name))
                .Select(name => Eq(key, Fit(Text(name), key.Type))).DefaultIfEmpty(False).Aggregate<IrExpression>(Or);

        private static IrExpression Supports(KeyAction action, IrExpression source) =>
            Intrinsic(IntrinsicId.LayoutSupports, IrType.Boolean, source, IrScalars.I32((int)Operation(action)));

        private static IrExpression Lookup(KeyAction action, IrExpression source, IrExpression name) =>
            action == KeyAction.Read ? Intrinsic(IntrinsicId.LayoutRead, Any, source, name) :
                Intrinsic(IntrinsicId.LayoutHas, IrType.Boolean, source, name, action == KeyAction.Has ? True : False);

        private IrExpression KeyCall(KeyAction action, IrExpression obj, IrExpression key, IrExpression? value = null, bool dataOnly = false)
        {
            if (Operation(action) == LayoutAccess.None ||
                obj.Type.Kind is IrTypeKind.Object or IrTypeKind.Shape && key.Type == IrType.String)
                return DispatchKey(action, obj, key, value, dataOnly: dataOnly);

            // Even a direct shape call can meet a linked plain literal.
            // Evaluate both operands once. These layouts have no symbol keys.
            var held = Local("receiver", obj.Type);
            var name = Local("key", key.Type);
            var source = Fit(Get(held), Any);
            var argument = Get(name);
            var fallback = DispatchKey(action, Get(held), argument, value, key, dataOnly: dataOnly);
            IrExpression missing = action == KeyAction.Read ? new IrExpression.Null(Any) : False;
            var answer = key.Type == IrType.String ? Lookup(action, source, argument) :
                key.Type.Kind == IrTypeKind.Object ? Cond(Is(argument, IrTypeOfKind.String),
                    Lookup(action, source, Fit(argument, IrType.String)), missing) : missing;
            return new IrExpression.Let(held, obj, new IrExpression.Let(name, key,
                Cond(Supports(action, source), answer, fallback)));
        }

        private IrExpression DispatchKey(KeyAction action, IrExpression obj, IrExpression key, IrExpression? value,
            IrExpression? originalKey = null, IrExpression? selector = null, bool dataOnly = false)
        {
            var slot = owner.KeySlot(action, here, out var shape).Slots[0];
            var receiver = new IrExpression.Narrow(Fit(obj, Any), shape) { NullMessage = $"{here}: expected an object with named properties" };
            IrExpression result = new IrExpression.ShapeCall(receiver, slot.Member, value is null ? [Fit(selector ?? key, Any)] : [Fit(key, Any), Fit(value, Any)], slot.Result);
            // spec: TS-ASSIGN-024(10). A generic property key can
            // be either a symbol or text. Only text selects an index.
            if (obj.Type.Kind is IrTypeKind.Object or IrTypeKind.Shape &&
                action is KeyAction.Has or KeyAction.Own or KeyAction.Read or KeyAction.Write)
            {
                if (key.Type == IrType.String) return OpenProperty(action, obj, key, value, dataOnly);
                if (key.Type.Kind == IrTypeKind.Object)
                    result = Cond(Is(key, IrTypeOfKind.String), OpenProperty(action, obj, Fit(key, IrType.String), value), result);
            }
            // This path can call a shape slot directly, even on a miss.
            owner.RequestKey(action, originalKey ?? key, direct: true, dataOnly);
            return CopiedSymbol(action, obj, key, value, result);
        }

        // spec: TS-ASSIGN-024(10). A generic key can reach the length
        // or a canonical integer index. The array keeps its own storage.
        private IrExpression IndexedProperty(KeyAction action, IrExpression obj, IrExpression key, bool text)
        {
            var number = Local("index", IrType.Number);
            var index = Get(number);
            var length = text ? TextOperation("length", obj) : Length(obj);
            var valid = And(And(Ge(index, Num(0)), Lt(index, length)), And(Eq(index, Trunc(index)), Eq(NumberText(index), key)));
            var size = Eq(key, Text("length"));
            var present = action is KeyAction.Has or KeyAction.Own;
            IrExpression read = present ? text ? valid : And(valid, JsonPresent(obj, index)) : Cond(valid,
                text ? Fit(owner.library.UnitAtOrAbsent(obj, index, false), Any) : new IrExpression.ArrayGetObject(Fit(obj, IrType.Object), index),
                new IrExpression.Null(Any));
            var result = Cond(size, present ? True : Fit(length, Any), new IrExpression.Let(number, owner.library.ParseFloat(key, true), read));
            // spec: TS-OBJECT-004(3). The in operator also inspects
            // the prototype when an array arrives through an open value.
            return action == KeyAction.Has && !text ? Or(result, LibraryHas(key, ArrayNames)) : result;
        }

        private void KeyAccess(Op op, IrExpression source, IrExpression name)
        {
            var receiver = Local("object", source.Type);
            var key = Local("key", name.Type);
            body.Add(Set(receiver, source));
            body.Add(Set(key, name));
            var write = op.Kind is OpKind.Write or OpKind.WriteAt;
            if (write || (op.Relies & (Relies.KeyPresent | Relies.InRange)) != 0)
            {
                var check = write ? KeyCall(KeyAction.Write, Get(receiver), Get(key), Value(op.Operands[^1])) :
                    KeyCall(KeyAction.Has, Get(receiver), name is IrExpression.String ? name : Get(key));
                var reason = op.Relies.HasFlag(Relies.InRange) ? "InRange" : "KeyPresent";
                body.Add(IrCode.If(Not(check), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: {reason}")));
            }
            if (write) return;
            var read = KeyCall(KeyAction.Read, Get(receiver), name is IrExpression.String ? name : Get(key));
            // spec: TS-ASSIGN-024(10). For a short record the witness
            // already supplies the getter for each declared key. An
            // extra property still needs the actual object's lookup.
            if (receiver.Type.IsShape && key.Type == IrType.String && op.Kind == OpKind.ReadAt &&
                owner.views[receiver.Type.Index].Members is { Length: > 0 and <= 3 } fields)
            {
                foreach (var member in fields)
                {
                    if (member.Kind != IrShapeMemberKind.Property || member.IsOptional ||
                        member.SymbolKey != null || member.WellKnownKey != null || member.ContractName != member.Name) continue;
                    var direct = new IrExpression.ShapeGet(Get(receiver), member.Name, member.Type);
                    read = Cond(Eq(Get(key), owner.KeyText(Text(member.Name))), Fit(direct, Any), read);
                }
            }
            // spec: CMP-HIL-005(5,7). An object read as a dictionary lacks keys as one does.
            if (op.Detail == "or absent" && owner.keyInputs.Any(input => op.Operands[0] == new Operand.Named(input)))
            {
                var present = TypeOf(op.Result!.Type);
                if (present.IsReference && present.Kind != IrTypeKind.Object) read = Fit(read, present.OrNull());
                KeepMissing(op.Result);
                Gives(op, read, keepStorage: TestedBeforeUse(op.Result));
                return;
            }
            Gives(op, read);
        }

        internal IrFunction KeyMethod(int index, IrShape view, KeyAction action, Place site,
            HashSet<string?>? names = null)
        {
            here = site;
            var target = Get(Local("this", IrType.Of(index)));
            var key = Get(Local("name", Any));
            var write = action == KeyAction.Write;
            var input = write ? Get(Local("value", Any)) : null;
            var fields = owner.classes[index].Fields;
            for (int i = 0; i < fields.Length; ++i)
            {
                var field = fields[i];
                if (FieldKey(target, i, field) is { } actual &&
                    (names == null || actual is not IrExpression.String text || names.Contains(text.Text)))
                {
                    // spec: TS-TOKEN-006(11). A text field cannot match a symbol.
                    var test = actual.Type == IrType.String
                        ? And(Is(key, IrTypeOfKind.String), Eq(new IrExpression.Narrow(key, IrType.String), owner.KeyText(actual)))
                        : Eq(key, Fit(actual, Any));
                    IrExpression present = !owner.autoFields.Contains((index, i)) && field.AssignedFlag is { } at ? new IrExpression.GetField(target, at, IrType.Boolean) : True;
                    // spec: TS-CLASS-008(5). The slot of an abstract declaration does not
                    // hide the accessor that implements it, which is found below.
                    if (field.AssignedFlag != null && !owner.autoFields.Contains((index, i)) &&
                        owner.slots.TryGetValue(index, out var accessors) && accessors.Exists(m => m.Member == field.Name &&
                            m.Kind == (write ? FunctionKind.Setter : FunctionKind.Getter))) test = And(test, present);
                    if (write)
                    {
                        var assign = FieldWrite(target, i, field, Fit(input!, field.Type));
                        body.Add(new IrStatement.If(test, [.. assign, Return(True)], []));
                    }
                    else if (action == KeyAction.Has && field.AssignedFlag != null && !owner.autoFields.Contains((index, i)))
                        body.Add(IrCode.If(And(test, Defined(target, field)), Return(True)));
                    else if (action is KeyAction.Has or KeyAction.Own)
                    {
                        if (action != KeyAction.Own || !owner.autoFields.Contains((index, i)))
                            body.Add(IrCode.If(test, Return(owner.autoFields.Contains((index, i)) ? True : Defined(target, field))));
                    }
                    else
                    {
                        var value = Fit(FieldRead(target, i, field, site.ToString()), Any);
                        // spec: CMP-IR-036(1). The flag guards the read itself.
                        body.Add(IrCode.If(test, Return(Cond(present, value, new IrExpression.Null(Any)))));
                    }
                }
                if (field.AssignedFlag is not null) ++i;
            }
            ExtraKey(index, target, key, action, input);
            if (action != KeyAction.Own && owner.slots.TryGetValue(index, out var methods))
                // spec: TS-TOKEN-004(10). Computed keys compare at run time.
                // Look on the derived prototype before its ancestors.
                for (var i = methods.Count - 1; i >= 0; --i)
                {
                    var method = methods[i];
                    if (method.Member?.StartsWith('#') == true || owner.abstractMethods.Contains(method)) continue;
                    var member = method.Key is Operand.MemberKey computed ? SavedKey(computed) : KeyName(method.Member!);
                    if (names != null && member is IrExpression.String name && !names.Contains(name.Text)) continue;
                    var test = Eq(key, Fit(member, Any));
                    if (action == KeyAction.Has) body.Add(IrCode.If(test, Return(True)));
                    else if (write && method.Kind == FunctionKind.Setter)
                        body.Add(new IrStatement.If(test, [Do(Invoke(method, target, [input!], owner.virtualSlots[index][i])), Return(True)], []));
                    else if (!write && method.Kind == FunctionKind.Getter)
                        body.Add(IrCode.If(test, Return(BoxResult(Invoke(method, target, [], owner.virtualSlots[index][i])))));
                    else if (!write && method.Kind == FunctionKind.Method && owner.ReadsMethod(member))
                        body.Add(IrCode.If(test, Return(Declaration(method, Any))));
                }
            // spec: TS-VALUE-014(1). An error subclass inherits stack
            // unless its own member above handled the read.
            if (owner.ErrorInstance(index) && action is KeyAction.Read or KeyAction.Has && (names == null || names.Contains("stack")))
                body.Add(IrCode.If(Eq(key, Fit(Text("stack"), Any)),
                    Return(action == KeyAction.Has ? True : Fit(StackText(target), Any))));
            body.Add(Return(action switch
            {
                KeyAction.Has when !owner.IsModule(index) => PrototypeKey(key, names),
                KeyAction.Read => new IrExpression.Null(Any),
                _ => False,
            }));
            var slot = view.Slots[0];
            return new(view.DebugName, IrFunctionKind.Method, index, slot.Parameters.Length, [.. locals], slot.Result, [.. body]);
        }
    }
}
