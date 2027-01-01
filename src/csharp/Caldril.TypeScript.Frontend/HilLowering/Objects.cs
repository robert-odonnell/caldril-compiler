using Caldril.Backend.Ir;
using Caldril.Hil;
using View = Caldril.Shapes.View;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly List<int> literals = [];

    // spec: CMP-HIL-008(4)
    private IrType Literal(View view, bool open = false)
    {
        List<IrField> layout = [];
        Dictionary<int, int> keys = [];
        string InternalName(string name)
        {
            while (view.Ordered.Any(m => m.Key.Name == name)) name = "." + name;
            return name;
        }
        foreach (var m in view.Ordered)
        {
            var type = accessorNames.Contains(m.Key.Name) || AccessorLiteral(view, m.Key.Name) || unionFields.Contains((view, m.Key.Name)) ||
                joinedRecords.Contains(view) && OpenArrayField(m) ? Any : TypeOf(m.Type);
            if (m.Key.Kind == Caldril.Shapes.KeyKind.Symbol)
            {
                if (m.Optional) throw new NotYetException("an optional symbol field");
                keys.Add(layout.Count, layout.Count + 1);
                layout.Add(new(InternalName(".#value" + layout.Count), type));
                layout.Add(new(InternalName(".#key" + layout.Count), SymbolType()));
            }
            else if (!m.Optional)
            {
                var stored = HandlerField(view, m.Key.Name, type);
                layout.Add(new(m.Key.Name, stored) { NativeContractType = nativeObjects ? NativeObjectField(m.Type, stored) : null });
            }
            else
            {
                layout.Add(new(m.Key.Name, Any)
                {
                    AssignedFlag = layout.Count + 1,
                    NativeContractType = nativeObjects ? NativeObjectField(m.Type, Any) : null,
                });
                layout.Add(new("<>present" + layout.Count, IrType.Boolean));
            }
        }
        foreach (var index in literals)
            if (openCopies.Contains(index) == open && !spaceLayouts.ContainsKey(index) && literalKeys.ContainsKey(index) == (keys.Count != 0) &&
                classes[index].Fields.SequenceEqual(layout)) return LiteralType(index, view);
        var next = classes.Count;
        literals.Add(next);
        if (open) openCopies.Add(next);
        if (keys.Count != 0) literalKeys[next] = keys;
        classes.Add(new IrClass($"<>literal{next}", null, [.. layout], []) { IsLiteral = true });
        return LiteralType(next, view);
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression Literal(Op op)
        {
            var type = StorageOf(op);
            // spec: TS-PATTERN-002(18). Independently inferred {} defaults
            // share a shape. The enclosing choice decides which one actually
            // supplies a dictionary and which one supplies a record.
            if (op.Result!.Type.Shape?.Value.Arms.ToArray() is [View { Ordered: [] } blank] && op.Parts.Count == 0 &&
                owner.rowTables.TryGetValue(blank, out var entries) && owner.TableOf(owner.TypeOf(entries)) is { } empty &&
                !(owner.Consumers(function, op.Result) is [{ Kind: OpKind.Give } give] &&
                  owner.StepsOf(function).Any(s => s.Kind == OpKind.If && s.Regions.Any(r => r.Body.Contains(give)) &&
                      s.Result?.Type.Shape?.Value.Arms.Any(t => t is View { Ordered.Length: > 0, Tail.Kind: not Caldril.Shapes.TailKind.Dictionary }) == true)))
                return DictionaryLiteral(op, empty);
            // spec: TS-ASSIGN-024(65). An initially empty
            // Partial<T> takes its keys from writes through keyof T.
            if (op.Parts.Count == 0 && (type.Kind == IrTypeKind.Object ||
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result!)).ToArray() is
                    [{ Kind: OpKind.Store, Variable: { } local }] &&
                local.Type.Shape?.Value.Arms.ToArray() is
                    [View { ClassName: null, Tail.Kind: Caldril.Shapes.TailKind.Open, Ordered: [] }]))
            {
                localValues.Add(op.Result!);
                return CopyKeys(op, IrType.Object);
            }
            if (type.IsShape && op.Result!.Type.Shape?.Value.Arms.ToArray() is [View view] && owner.ItemView(view))
                type = owner.rowTables.TryGetValue(view, out var dictionary) ? owner.TypeOf(dictionary) : owner.Literal(owner.WithDestination(view));
            // spec: TS-PATTERN-004(4). Spreading another copy must
            // visit the keys in their actual order, including hidden keys.
            if (op.Parts.Any(p => p.Kind == PartKind.Computed && !IsSymbolPart(p) || p.Kind == PartKind.Spread &&
                (p.Value.TypeOf.Shape == null || TypeOf(p.Value.TypeOf) is not { Kind: IrTypeKind.Class, IsNullable: false } source ||
                    !owner.literalKeys.ContainsKey(source.Index))))
                return CopyObject(op);
            // A homogeneous literal can use dictionary slots for its text
            // fields. Its symbols still need the separate key table.
            if (owner.TableOf(type) is { } table)
                return op.Parts.Any(IsSymbolPart) ? CopyObject(op) : DictionaryLiteral(op, table);
            if (type.Kind != IrTypeKind.Class || !owner.classes[type.Index].IsLiteral) throw new NotYetException("an open literal");
            type = LiteralStorage(op, type);
            Dictionary<string, IrExpression> members = new(StringComparer.Ordinal);
            List<(string Name, IrExpression Present, IrExpression Value)> optional = [];

            void Put(string name, IrExpression value)
            {
                optional.RemoveAll(p => p.Name == name);
                members[name] = value;
            }
            var fieldsOfLiteral = owner.classes[type.Index].Fields;
            Queue<(string Key, string Value)> symbols = new();
            if (owner.literalKeys.TryGetValue(type.Index, out var keys))
                foreach (var (item, key) in keys) symbols.Enqueue((fieldsOfLiteral[key].Name, fieldsOfLiteral[item].Name));
            foreach (var part in op.Parts)
            {
                if (IsSymbolPart(part))
                {
                    SymbolPart(part, symbols, Put);
                    continue;
                }
                if (part.Kind == PartKind.Spread)
                {
                    var from = Value(part.Value);
                    if (from.Type.Kind != IrTypeKind.Class || from.Type.IsNullable || !owner.classes[from.Type.Index].IsLiteral)
                        throw new NotYetException("spreading an open value");
                    var fields = owner.classes[from.Type.Index].Fields;
                    for (int i = 0; i < fields.Length; i++)
                    {
                        var field = fields[i];
                        var value = FieldRead(from, i, field, here.ToString());
                        if (field.AssignedFlag is not { } flag)
                        {
                            if (MayCall(from, field))
                            {
                                // Run a getter even when a later key replaces its value.
                                var copied = Local("copied", value.Type);
                                body.Add(Set(copied, value));
                                value = Get(copied);
                            }
                            Put(field.Name, value);
                        }
                        else
                        {
                            optional.Add((field.Name, new IrExpression.GetField(from, flag, IrType.Boolean), value));
                            ++i;
                        }
                    }
                    continue;
                }
                if (part is { Kind: PartKind.Getter or PartKind.Setter, Name: { } key })
                {
                    Put(key, BuildAccessor(part, members.GetValueOrDefault(key)));
                    continue;
                }
                if (part is { Kind: PartKind.Method, Name: { } name, Value: Operand.Code method })
                {
                    Make(method.Function);
                    Put(name, Closure(method.Function));
                    continue;
                }
                if (part.Kind != PartKind.Member || part.Name is null) throw new NotYetException("a literal with " + part.Kind);
                Put(part.Name, wider.Contains(part.Value) ? Inspect(part.Value) : Value(part.Value));
            }
            var layout = owner.classes[type.Index].Fields;
            // spec: TS-RECORD-004(27). A declared optional field has
            // no position until it is actually created.
            string[]? order = null;
            if (layout.Any(f => f.AssignedFlag != null))
            {
                var names = owner.DataFields(type.Index).Select(item => item.Field.Name).ToHashSet(StringComparer.Ordinal);
                order = members.Keys.Where(names.Contains).ToArray();
            }
            List<IrFieldValue> fieldsToSet = [];
            for (int i = 0; i < layout.Length; i++)
            {
                var field = layout[i];
                if (members.Remove(field.Name, out var member))
                {
                    fieldsToSet.Add(new(i, Fit(member, field.Type)));
                    if (field.AssignedFlag is { } flag) fieldsToSet.Add(new(flag, True));
                }
                else if (field.AssignedFlag is null) throw new NotYetException("a literal whose type omits members");
                if (field.AssignedFlag is not null) ++i;
            }
            if (members.Count != 0) throw new NotYetException("a literal whose type omits members");
            var initial = new IrExpression.InitializeObject(type.Index, [.. fieldsToSet]);
            if (optional.Count == 0 && order == null) return initial;

            // spec: TS-PATTERN-004(4)
            // Only a present key can replace a member supplied by an earlier spread.
            var result = Local("literal", type);
            body.Add(Set(result, initial));
            if (order != null) BeginOrder(Get(result), order);
            foreach (var (key, present, value) in optional)
            {
                var index = 0;
                while (index < layout.Length && layout[index].Name != key) ++index;
                if (index == layout.Length) throw new NotYetException("a literal whose type omits members");
                var writes = FieldWrite(Get(result), index, layout[index], Fit(value, layout[index].Type));
                body.Add(new IrStatement.If(present, [.. writes], []));
            }
            return Get(result);
        }

        private void Member(Op op)
        {
            var name = op.Name!;
            var write = op.Kind is OpKind.Write or OpKind.WriteAccessor;
            var source = Resolve(op.Operands[0]);
            if (op.Detail is "define" or "behind" && function is { IsStatic: true, Class: { IsMadeAnew: true } local } &&
                source is Operand.Named { Variable.Kind: VariableKind.This } && owner.localStatics.TryGetValue((local, name), out var localSlot))
            {
                var scope = ScopeOf(local);
                Access(scope, localSlot, owner.classes[scope.Type.Index].Fields[localSlot]);
                return;
            }
            var c = NamedClass(source);
            if (c is not null)
            {
                RequireClass(c);
                var receiver = c;
                for (; c is not null; c = owner.Parent(c))
                {
                    var kind = write ? FunctionKind.Setter : FunctionKind.Getter;
                    if (c.Functions.Find(f => f.IsStatic && f.Kind == kind && f.Member == name) is { } accessor)
                    {
                        Gives(op, Invoke(accessor, null, write ? [Value(op.Operands[1])] : [], through: receiver));
                        return;
                    }
                    if (op.Detail is not ("define" or "behind") && StaticAccessor(c, name))
                    {
                        if (write) body.Add(CannotWrite(name));
                        else Gives(op, new IrExpression.Null(Any), keepStorage: Observed(op));
                        return;
                    }
                    if (owner.localStatics.TryGetValue((c, name), out var localSlotIndex))
                    {
                        var access = LocalStatic(receiver, c, name, write ? ClassAction.Set : ClassAction.Get,
                            localSlotIndex, write ? [Value(op.Operands[1])] : []);
                        if (!write) Gives(op, access);
                        return;
                    }
                    if (owner.statics.TryGetValue((c, name), out var at))
                    {
                        if (op.Detail is "define" or "behind")
                        {
                            Access(State, at, owner.fields[at]);
                            if (op.Detail == "define") RememberStatic(receiver, name, at);
                        }
                        else if (write) SetStatic(receiver, c, name, at, Value(op.Operands[1]));
                        else Gives(op, GetStatic(receiver, c, name, at));
                        return;
                    }
                    if (!write && c.Functions.Find(f => f.IsStatic && f.Kind == FunctionKind.Method && f.Member == name) is { } declared)
                    {
                        Gives(op, Declaration(declared, TypeOf(op.Result!.Type)));
                        return;
                    }
                }
                if (!write && ClassMember(receiver, name) is { } builtin) { Gives(op, builtin); return; }
                throw new NotYetException("a static member without a field");
            }
            var target = Receiver(source);
            // spec: CMP-HIL-005(1,9). A missing key gives undefined.
            if (!write && partialRows.TryGetValue(source, out var fallback))
            {
                var view = TypeOf(source.TypeOf);
                if (!view.IsShape || owner.views[view.Index].Member(name) is not { Kind: IrShapeMemberKind.Property } property)
                    throw new NotYetException("a record default without a property view");
                var ordinary = new IrExpression.ShapeGet(new IrExpression.Narrow(target, view), name, property.Type);
                var fields = owner.classes[fallback.Index].Fields;
                IrExpression alternative = new IrExpression.Null(Any);
                for (var index = 0; index < fields.Length; index++)
                    if (fields[index].Name == name)
                        alternative = Fit(FieldRead(new IrExpression.Narrow(target, fallback), index, fields[index], here.ToString()), Any);
                Gives(op, Cond(new IrExpression.InstanceOf(target, fallback.Index), alternative, Fit(ordinary, Any)));
                return;
            }
            if (op.Detail == "behind" && function.Class is { } declaring &&
                owner.autoBacking.TryGetValue((declaring, name), out var atSlot))
            {
                var field = owner.classes[target.Type.Index].Fields[atSlot];
                if (op.Operands[1] != Operand.Undefined || field.Type.IsNullable)
                    body.AddRange(RawWrite(target, atSlot, field, Fit(Value(op.Operands[1]), field.Type)));
                return;
            }
            if (!write && target.Type.Kind == IrTypeKind.Object &&
                name is "size" or "length" or "byteLength" or "byteOffset" or "buffer" or "BYTES_PER_ELEMENT" &&
                BuiltinUnion(op, target, name, null)) return;
            if (!write && (ReadLibraryObject(op, target, name) || ByteUnionRead(op, target))) return;
            if (!write && owner.ByteKind(target.Type) is { } kindOfView)
            {
                // The VM always backs a view with an ArrayBuffer, even where the declaration says ArrayBufferLike.
                Gives(op, ByteMember(target, kindOfView, name), keepStorage: name == "buffer");
                return;
            }
            if (target.Type.Kind == IrTypeKind.Function && (source is Operand.Named { Variable.Kind: VariableKind.This } ||
                !write && name is "name" or "length") ||
                target.Type.Kind == IrTypeKind.Object && source.TypeOf.Shape?.Value.Arms.Contains(Caldril.Shapes.Ty.Function) == true)
            {
                Gives(op, StaticField(op, target));
                return;
            }
            if (owner.TableOf(target.Type) is { } table)
            {
                if (name == "size" && !write && source.TypeOf.Shape?.Value.Arms.Any(t => t is Hil.HilShapes.Builtin) == true)
                    Gives(op, Caldril.TypeScript.Runtime.RuntimeLibrary.CollectionSize(table, target));
                else DictionaryAccess(op, target, table, Text(name));
                return;
            }
            // spec: CMP-HIL-012(1). An array union has a common length,
            // even if each branch stores its elements differently.
            if (!write && name == "length" && target.Type == IrType.Object && source.TypeOf.Only(Kinds.Array) && !localValues.Contains(source))
            {
                Gives(op, Length(target));
                return;
            }
            if (target.Type == IrType.Object && !write && name == "length" &&
                (source.TypeOf.Shape?.Value.Arms.Any(t => LengthConstraint(t) || IterableWithLength(t)) == true ||
                 source.TypeOf.Only(Kinds.String | Kinds.Array | Kinds.Absent)))
            {
                Gives(op, OpenProperty(KeyAction.Read, target, Text(name)));
                return;
            }
            if (target.Type == IrType.String && !write && name == "length")
            {
                Gives(op, TextOperation(name, target));
                return;
            }
            if (owner.IsRegex(target.Type, true) && name == "length" && !write)
            {
                Gives(op, RegexCall("count", IrType.Number, target));
                return;
            }
            if (owner.IsRegex(target.Type, true) && name is "index" or "input" && !write)
            {
                // With g, match gives the texts alone. A single match has both properties.
                var index = new IrExpression.GetField(target, 1, IrType.Number);
                IrExpression member = name == "index" ? index : new IrExpression.GetField(target, 2, IrType.String);
                var place = TypeOf(op.Result!.Type);
                Gives(op, place.IsNullable ? Cond(Lt(index, Num(0)), new IrExpression.Null(place), Fit(member, place)) : member);
                return;
            }
            if (owner.IsIndices(target.Type) && name == "length") target = IndexPairs(target);
            if (target.Type.IsArray && name == "length")
            {
                if (write)
                {
                    var length = Fit(Value(op.Operands[1]), IrType.Number);
                    ValidLength(length);
                    body.Add(IrCode.If(Gt(length, Length(target)), new IrStatement.Trap(Caldril.Bytecode.TrapCode.InvalidArray, $"{here}: NoHoles")));
                    var truncate = owner.library.ArraySetLength(target, length);
                    body.Add(Do(MoveHoles("length", target, truncate)));
                }
                else Gives(op, Length(target));
                return;
            }
            // spec: TS-VALUE-002(26). Both paths read the current
            // field. An imported Error cannot acquire a local method.
            if (!write && target.Type.Kind == IrTypeKind.Object && name is "name" or "message" &&
                source.TypeOf.Shape?.Value.Arms.Where(t => t is View).ToArray() is [View description] && ErrorTextView(description))
            {
                var error = owner.ErrorClass("Error");
                var held = Local("reason", Any);
                var original = Get(held);
                var view = owner.Project(original, owner.Interface(description), here);
                Gives(op, new IrExpression.Let(held, Fit(target, Any), Cond(new IrExpression.InstanceOf(original, error),
                    new IrExpression.GetField(new IrExpression.Narrow(original, IrType.Of(error)), name == "message" ? 0 : 1, IrType.String),
                    new IrExpression.ShapeGet(view, name, IrType.String))));
                return;
            }
            if (target.Type.Kind == IrTypeKind.Object &&
                source.TypeOf.Shape?.Value.Arms.ToArray() is [View errorRecord] && owner.errorRecords.Contains(errorRecord))
            {
                KeyAccess(op, target, Text(name));
                return;
            }
            // spec: TS-SYNTAX-014(15). A dictionary and a literal
            // can supply the same property through different lookups.
            if (target.Type.Kind == IrTypeKind.Object && source.TypeOf.Shape?.Value.Arms.OfType<View>()
                .Any(v => v.Tail.Kind == Caldril.Shapes.TailKind.Dictionary) == true)
            {
                if (!write && (op.Relies & ~Relies.PlainMember) == Relies.None && TestedBeforeUse(op.Result!) && Observed(op))
                    Gives(op, OpenProperty(KeyAction.Read, target, Text(name)), keepStorage: true);
                else KeyAccess(op, target, Text(name));
                return;
            }
            // A discriminated union has no single nominal layout. Take just the common member.
            if (target.Type.Kind == IrTypeKind.Object && source.TypeOf.Shape?.Value.Arms is { } arms &&
                arms.All(a => a is View v && v.Ordered.Any(m => m.Key.Name == name && m.Kind == Caldril.Shapes.MemberKind.Data)))
            {
                // spec: TS-JSON-001(30). This test gave us the key
                // only. Use the receiver's own lookup for its value.
                if (arms.OfType<View>().All(v => v.Ordered.All(m => m.Type == Caldril.Shapes.Ty.Unknown)))
                {
                    KeyAccess(op, target, Text(name));
                    return;
                }
                // spec: TS-ASSIGN-011(9). A field declared by every
                // arm can still be absent on the selected object.
                var optional = !write && arms.OfType<View>().Any(v => v.Ordered.Any(m => m.Key.Name == name && m.Optional));
                var property = new Caldril.Shapes.Member(new Caldril.Shapes.Key(name), Caldril.Shapes.Ty.Unknown,
                    Optional: optional, Readonly: !write);
                target = Fit(target, owner.Interface(new View([property])));
            }
            if (target.Type.IsShape)
            {
                var m = owner.views[target.Type.Index].Member(name);
                if (!write && m is { Kind: IrShapeMemberKind.Method } && MethodValue(op, TypeOf(op.Result!.Type)) is { } read)
                {
                    Gives(op, read);
                    return;
                }
                // spec: TS-ASSIGN-030(9). A constraint exposes only
                // part of the object returned by a generic function.
                if (m is null)
                {
                    KeyAccess(op, Fit(target, Any), Text(name));
                    return;
                }
                if (m.Kind != IrShapeMemberKind.Property) throw new NotYetException("a method as a property");
                // spec: CMP-HIL-005(9,11). A literal can hold a wider default
                // under this name. A test takes the value as it is.
                if (!write && op.Result!.Type.Only(Kinds.Primitive) && owner.accessorLiterals.Any(slot => slot.Name == name) &&
                    (op.Relies & ~Relies.PlainMember) == Relies.None && TestedBeforeUse(op.Result) && Observed(op))
                {
                    Gives(op, OpenProperty(KeyAction.Read, Fit(target, Any), Text(name)), keepStorage: true);
                    return;
                }
                if (write) body.Add(new IrStatement.ShapeSet(target, name, Fit(Value(op.Operands[1]), m.Type)));
                else Gives(op, new IrExpression.ShapeGet(target, name, m.Type));
                return;
            }
            if (target.Type.Kind == IrTypeKind.Object)
            {
                KeyAccess(op, target, Text(name));
                return;
            }
            // spec: TS-PATTERN-021(8). A pair inherits the same
            // array functions as the receiver of an ordinary read.
            if (!write && target.Type.IsArray && KeyIndex(name) != uint.MaxValue)
            {
                Gives(op, IndexedProperty(KeyAction.Read, target, Text(name), false));
                return;
            }
            if (!write && target.Type.IsArray && ArrayNames.Contains(name) &&
                op.Result!.Type.Shape?.Value.Arms.OfType<Hil.HilShapes.Callable>().Any() == true)
            {
                Gives(op, Unbound("Array", name, TypeOf(op.Result.Type)));
                return;
            }
            if (target.Type.Kind != IrTypeKind.Class) throw new NotYetException($"a member of a {target.Type.Kind}");
            if (op.Detail == "super" && SuperAccessor(name, write) is { } inherited)
            {
                Gives(op, Invoke(inherited, target, write ? [Value(op.Operands[1])] : []));
                return;
            }
            var layout = owner.classes[target.Type.Index].Fields;
            for (var i = 0; i < layout.Length; i++)
                if (layout[i].Name == owner.FieldName(name, op.Class)) { Access(target, i, layout[i]); return; }
            // An abstract accessor has no body at the read site. Its
            // implementation is the one in the receiver's virtual table.
            if (owner.slots.TryGetValue(target.Type.Index, out var methods))
            {
                var kind = write ? FunctionKind.Setter : FunctionKind.Getter;
                if (!write && ObserveGetter(op, target, name)) return;
                var slot = methods.FindIndex(m => m.Kind == kind && m.Member == name);
                if (slot >= 0)
                {
                    Gives(op, Invoke(methods[slot], target, write ? [Value(op.Operands[1])] : [], owner.virtualSlots[target.Type.Index][slot]));
                    return;
                }
            }
            if (!write && op.Result is { } result && TypeOf(result.Type) is { Kind: IrTypeKind.Function } signature &&
                MethodValue(op, signature) is { } method) { Gives(op, method); return; }
            if (name == "stack" && owner.ErrorInstance(target.Type.Index))
            {
                if (write) body.Add(SetStack(target, Fit(Value(op.Operands[1]), IrType.String)));
                else Gives(op, StackText(target));
                return;
            }
            if (!write && name == "constructor" && !owner.classes[target.Type.Index].IsLiteral)
            {
                Gives(op, InstanceConstructor(target));
                return;
            }
            throw new NotYetException("a member without a field");

            void Access(IrExpression self, int slot, IrField field)
            {
                if (!write)
                {
                    var value = FieldRead(self, slot, field, here.ToString());
                    // A subclass can declare a narrower type for Error.cause.
                    // The base constructor still stores the original unknown value.
                    if (slot == 2 && field.Name == "cause" && self.Type.Kind == IrTypeKind.Class &&
                        owner.ErrorInstance(self.Type.Index) && op.Relies.HasFlag(Relies.FirstValue))
                        value = Fit(value, TypeOf(op.Result!.Type));
                    Gives(op, value);
                }
                // spec: TS-VALUE-002(26). Only an actual store supplies the cause, even when it stores undefined.
                else if (owner.runtimeFunctions.Contains(function) && field.Name == "cause" && self.Type.Kind == IrTypeKind.Class &&
                    owner.ErrorInstance(self.Type.Index) && slot == 2)
                {
                    if (op.Detail == "define" && op.Operands[1] == Operand.Undefined) return;
                    body.Add(new IrStatement.SetField(self, slot, Fit(Value(op.Operands[1]), field.Type)));
                    body.Add(new IrStatement.SetField(self, 3, True));
                }
                else if (op.Operands[1] == Operand.Undefined && op.Detail is "define" or "behind" && !field.Type.IsNullable)
                {
                    // spec: TS-CLASS-015(2). A fully initialized layout
                    // has no presence bit to clear before its first store.
                    if (field.AssignedFlag != null) DefineEmpty(self, field);
                }
                else
                {
                    // spec: VM-LAYOUT-011(5). A constructor may install a
                    // read view only if every use of the field is a read.
                    var value = Value(op.Operands[1]);
                    var read = field.Type.IsArray && field.Type != value.Type && ReadsOnly(function, op.Operands[1]);
                    body.AddRange(FieldWrite(self, slot, field, Fit(value, field.Type, read)));
                }
            }
        }
    }
}
