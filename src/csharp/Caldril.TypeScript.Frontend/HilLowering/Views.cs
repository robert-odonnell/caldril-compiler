using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Bytecode;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly List<IrShape> views = [];
    private readonly Dictionary<(IrType From, int To), Place> conversions = [];

    // spec: CMP-HIL-007(5), CMP-HIL-011(1). A private closure entry
    // occupies a view number even if only a generated reader calls it.
    // Reserve it before a later checked request can claim the same slot.
    private IrType DispatchView(string name, int arity, bool value)
    {
        var id = views.Count;
        views.Add(new(name, [IrShapeMember.Method(name, [.. Enumerable.Repeat(Any, arity)], value ? Any : IrType.Boolean)]));
        return IrType.ShapeOf(id);
    }

    // spec: RMOD-IDENTITY-005(1). The logical view keeps its declared
    // member types even when several views can use one dispatch table.
    private readonly Dictionary<View, int> viewIds = [];
    private readonly Dictionary<(int View, string Member), Ty> readOnlyMaps = [];

    // spec: CMP-HIL-011(1)
    private IrType Interface(View view)
    {
        if (viewIds.TryGetValue(view, out var known)) return IrType.ShapeOf(known);
        var id = views.Count;
        viewIds.Add(view, id);
        views.Add(null!);
        try
        {
            views[id] = new IrShape("view" + id, [.. view.Ordered.Where(m => m.Key.Kind != KeyKind.Symbol).Select(Member)]);
        }
        catch
        {
            viewIds.Remove(view);
            throw;
        }
        return IrType.ShapeOf(id);

        IrShapeMember Member(Member m)
        {
            if (m.Key.Kind != KeyKind.Text)
                throw new NotYetException("a view with an unknown key");
            // spec: CMP-HIL-009(8). The dispatch slot is erased. Retain the
            // reader's table type until the concrete field is known.
            if (m.Type.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "ReadonlyMap" }])
                readOnlyMaps[(id, m.Key.Name)] = m.Type;
            var type = m.Kind == MemberKind.Method ? TypeOf(m.Type) :
                m.Type.Arms.All(t => t is Atom || t is View { Tail.Kind: not TailKind.Exact } ||
                t is Caldril.TypeScript.Frontend.Hil.HilShapes.Callable) ? TypeOf(m.Type) : Any;
            // spec: TS-CLASS-028(3). Optional methods can be absent
            // or explicitly undefined. Read the value before calling it.
            if (m.Kind == MemberKind.Method && type.Kind != IrTypeKind.Function)
                throw new NotYetException("an optional or overloaded method");
            if (m.Kind != MemberKind.Method || m.Optional)
            {
                return IrShapeMember.Property(m.Key.Name, m.Optional ? Any : Carrier(type)) with
                {
                    IsOptional = m.Optional, IsReadonly = m.Readonly, Declared = type,
                };
            }
            var signature = signatures[type.Index];
            return IrShapeMember.Method(m.Key.Name, [.. signature.Parameters.Select(Carrier)], Carrier(signature.Result)) with
            {
                DeclaredParameters = signature.Parameters, Declared = signature.Result,
            };
        }

        static IrType Carrier(IrType type) => IrShape.IsCarrier(type) || type == IrType.Void ? type : Any;
    }

    private readonly Dictionary<(string, IrType), IrType> methodProperties = [];

    private IrType MethodProperty(string name, IrType signature)
    {
        if (methodProperties.TryGetValue((name, signature), out var existing)) return existing;
        var view = IrType.ShapeOf(views.Count);
        views.Add(new("method" + views.Count,
            [IrShapeMember.Property(name, Any) with { Declared = signature, IsReadonly = true }]));
        return methodProperties[(name, signature)] = view;
    }

    // spec: VM-LOAD-016(1). Containers share storage for views
    // with one dispatch contract. Keep the exact view for checks.
    private readonly Dictionary<string, int> containerViews = [];

    private IrType ContainerItem(IrType item)
    {
        if (!item.IsShape || views[item.Index] is not { } view) return item;
        if (!containerViews.TryGetValue(view.Key, out var id)) containerViews.Add(view.Key, id = item.Index);
        return item.IsNullable ? IrType.ShapeOf(id).OrNull() : IrType.ShapeOf(id);
    }


    private void Converts(IrType from, IrType to, Place at)
    {
        conversions.TryAdd((from.NonNull(), to.Index), at);
    }

    // A class and every subclass must implement each view it can reach, including views of views.
    // spec: CMP-HIL-011(3)
    private readonly HashSet<(int Class, int Shape)> witnessed = [];

    private void Conform()
    {
        var done = witnessed;
        int before;
        do
        {
            before = done.Count;
            ProjectAll();
            foreach (var ((from, to), site) in conversions.ToArray())
                for (int i = 1; i < classes.Count; i++)
                    if ((from.IsShape ? done.Contains((i, from.Index)) : Derives(i, from.Index)) && done.Add((i, to))) Witness(i, to, site);
            ConformTables(Witness);
        } while (before != done.Count || HasUnmatched);

        void Witness(int i, int to, Place site)
        {
            current = (site, null);
            var listed = classes[i].Conformances;
            var found = listed.FirstOrDefault(c => views[c.Shape].Key == views[to].Key);
            if (found is not null)
            {
                classes[i] = classes[i] with
                {
                    Conformances = listed.Replace(found, found with { Views = found.Views.Add(to) }),
                };
                return;
            }
            // A slot of the table can only be filled from its entries.
            var isTable = i == tableClass;
            var witness = new FunctionLowering(this, program.Modules[0].Start);
            var mapped = new IrConformance(to, [.. views[to].Slots.Select(s =>
                isTable ? new FunctionLowering(this, program.Modules[0].Start).TableSlot(to, s, site) : witness.Slot(i, to, s, site))]) { Views = [to] };
            classes[i] = classes[i] with { Conformances = classes[i].Conformances.Add(mapped) };
        }
    }

    // One reader or writer of a property serves every view that asks for the same thing. An object type whose
    // members are all optional fits every layout, so a table per view would repeat them for each class.
    // spec: CMP-HIL-011(3)
    private readonly record struct PropertySlot(int Owner, int Field, IrType Type, string Member, IrShapeSlotKind Kind,
        IrType Carrier, IrType? Declared, bool IsOptional, Ty? Map, bool HasCopies, bool IsRest, Place Site);

    private readonly Dictionary<PropertySlot, (int Function, Place Site)> propertySlots = [];

    private readonly HashSet<(int Owner, string Name)> slotNames = [];

    private PropertySlot Describe(int id, int view, IrShapeSlot slot, Place site)
    {
        var member = views[view].Member(slot.Member);
        var fields = classes[id].Fields;
        int at = -1;
        for (int i = 0; i < fields.Length && at < 0; i++) if (fields[i].Name == slot.Member) at = i;
        var field = at < 0 ? default : fields[at].Type;
        var copies = openCopies.Contains(id) || classes[id].IsLiteral && HasCopies;
        // Where nothing in the class answers to the name, only the writer's message has it.
        var isMissing = at < 0 && !copies && member?.IsOptional == true && member.Declared is not { Kind: IrTypeKind.Function } &&
            Accessor(id, slot.Member, FunctionKind.Getter) is null;
        // A field stands where its first class put it. A name that a class lacks, its bases lack too.
        if (at >= 0 || isMissing)
            while (classes[id].Base is { } parent && (isMissing || at < classes[parent].Fields.Length &&
                classes[parent].Fields[at] is var above && above.Name == slot.Member && above.Type == field)) id = parent;
        // What can trap says where the view was asked for, so it serves that place alone.
        var isPlain = isMissing || at >= 0 && slot.Kind == IrShapeSlotKind.Get && fields[at].AssignedFlag is null &&
            field.Kind != IrTypeKind.Function && !liveFields.ContainsKey((id, at)) && !autoFields.Contains((id, at));
        return new(id, at, field, isMissing && slot.Kind == IrShapeSlotKind.Get ? "" : slot.Member, slot.Kind,
            slot.Kind == IrShapeSlotKind.Get ? slot.Result : slot.Parameters[0], isMissing ? null : member?.Declared,
            member?.IsOptional == true, readOnlyMaps.GetValueOrDefault((view, slot.Member)), copies,
            field.Kind == IrTypeKind.Function && rest.Contains(field.Index), isPlain ? default : site);
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression.ShapeCall Through(IrExpression receiver, string name, IrExpression[] args)
        {
            var m = owner.views[receiver.Type.Index].Member(name);
            if (m is not { Kind: IrShapeMemberKind.Method } || args.Length != m.Parameters.Length)
                throw new NotYetException("a call through a function property");
            return new IrExpression.ShapeCall(receiver, name, [.. args.Select((a, i) => Fit(a, m.Parameters[i]))], m.Type);
        }

        private bool fieldDispatch;

        internal int Slot(int id, int view, IrShapeSlot slot, Place site)
        {
            if (slot.Kind == IrShapeSlotKind.Call) return NewSlot(id, view, slot, site);
            var wanted = owner.Describe(id, view, slot, site);
            if (!owner.propertySlots.TryGetValue(wanted, out var made))
                owner.propertySlots.Add(wanted, made = (NewSlot(wanted.Owner, view, slot, site), site));
            // The writer of a missing field names one place only while it has one.
            else if (made.Site != site && owner.functions[made.Function] is { Body: [IrStatement.Trap missing] } writer)
                owner.functions[made.Function] = writer with { Body = [missing with { Message = $"missing writable field {slot.Member}" }] };
            return made.Function;
        }

        private int NewSlot(int id, int view, IrShapeSlot slot, Place site)
        {
            here = site;
            locals.Clear();
            body.Clear();
            var target = Get(Local("this", IrType.Of(id)));
            var args = slot.Parameters.Select((t, i) => Get(Local("arg" + i, t))).ToArray();
            var fields = owner.classes[id].Fields;
            var index = Array.FindIndex(fields.ToArray(), f => f.Name == slot.Member);
            // A base takes a reader for each of its subclasses' views as well as for its own.
            var name = $"<>view{view}.{slot.Index}";
            while (!owner.slotNames.Add((id, name))) name += "'";
            if (slot.Kind == IrShapeSlotKind.Call)
            {
                var method = owner.slots.GetValueOrDefault(id)?.Find(m => m.Member == slot.Member && m.Kind == FunctionKind.Method);
                if (index < 0 && method != null && owner.Result(method) == slot.Result &&
                    method.Parameters.All(p => !p.IsRest) &&
                    method.Parameters.Select(owner.Parameter).SequenceEqual(slot.Parameters))
                    return owner.IndexOf(method);
                // spec: TS-CLASS-013(7). A required override can still
                // occupy its base's nullable field. Check at the call.
                // A property can be replaced after the view is taken. Read it at the call.
                IrExpression call;
                if (target.Type == owner.date) call = DateMember(target, slot.Member, args);
                else if (index >= 0 && fields[index].Type.Kind == IrTypeKind.Function)
                {
                    var field = Fit(FieldRead(target, index, fields[index], site.ToString()), fields[index].Type.NonNull());
                    fieldDispatch = true;
                    call = owner.HasLiteralMethods ? WithReceiver(target, field, args) : Apply(field, args);
                }
                else if (index < 0 && owner.Accessor(id, slot.Member, FunctionKind.Getter) is { } reader &&
                    owner.Result(reader).Kind == IrTypeKind.Function)
                    call = owner.HasLiteralMethods ? WithReceiver(target, Invoke(reader, target, []), args) :
                        Apply(Invoke(reader, target, []), args);
                else if ((owner.openCopies.Contains(id) || index >= 0 && fields[index].Type.Kind == IrTypeKind.Object) &&
                    owner.views[view].Member(slot.Member) is { Declared: { } result } member)
                {
                    // spec: TS-PATTERN-006(31). Check an erased field
                    // at the signature through which it is called.
                    var type = owner.Signature(member.DeclaredParameters, result);
                    var item = index >= 0 ? FieldRead(target, index, fields[index], site.ToString()) :
                        CopiedFunction(target, slot.Member);
                    call = owner.HasLiteralMethods ? WithReceiver(target, Fit(item, type), args) :
                        Apply(Fit(item, type), args);
                }
                else call = Invoke(method ?? throw new NotYetException("a view with a missing method"), target, args);
                // spec: CMP-HIL-011(2). A method dispatched through
                // object? still owes its declared record to the caller.
                if (slot.Result == Any && owner.views[view].Member(slot.Member)?.Declared is { IsShape: true } declared &&
                    call.Type.Kind == IrTypeKind.Class && owner.classes[call.Type.Index].IsLiteral)
                    call = Fit(call, declared);
                if (slot.Result == IrType.Void) body.Add(Do(call));
                // spec: TS-CLASS-011(9). A void method contributes undefined to a union.
                // spec: TS-VALUE-011(21). A function field can be
                // replaced by one that returns an observable value.
                else if (call is IrExpression.CallValue supplied && call.Type == IrType.Void)
                    body.Add(Return(Fit(ObservedVoid(supplied), slot.Result)));
                else if (call.Type == IrType.Void) body.Add(Return(Fit(BoxResult(call), slot.Result)));
                else body.Add(Return(Fit(call, slot.Result)));
            }
            else if (index < 0 && owner.openCopies.Contains(id))
                CopySlot(target, slot, args, owner.views[view].Member(slot.Member)!.IsOptional);
            else if (index < 0 && owner.Accessor(id, slot.Member, FunctionKind.Getter) is { } getter)
            {
                // spec: TS-SYNTAX-014(13). Run each accessor on the
                // original receiver, including subsequent reads.
                if (slot.Kind == IrShapeSlotKind.Get)
                    body.Add(Return(Fit(Invoke(getter, target, []), slot.Result)));
                else if (owner.Accessor(id, slot.Member, FunctionKind.Setter) is { } setter)
                    body.Add(Do(Invoke(setter, target, args)));
                else
                    body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, $"{site}: property has no setter"));
            }
            else if (index < 0 && owner.views[view].Member(slot.Member)?.Declared is { Kind: IrTypeKind.Function } &&
                owner.slots.GetValueOrDefault(id)?.Find(m => m.Kind == FunctionKind.Method && m.Member == slot.Member) is { } declaration)
            {
                if (slot.Kind == IrShapeSlotKind.Get)
                    body.Add(Return(Declaration(declaration, Any)));
                else
                    body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, $"{site}: method is not writable"));
            }
            else if (index < 0)
            {
                if (owner.views[view].Member(slot.Member)?.IsOptional != true)
                    throw new NotYetException("a view with a missing field");
                if (slot.Kind == IrShapeSlotKind.Get)
                {
                    // spec: TS-PATTERN-004(4). A spread can carry a key
                    // outside its layout that this optional member exposes.
                    if (owner.classes[id].IsLiteral && owner.HasCopies)
                        ExtraKey(id, target, Text(slot.Member), KeyAction.Read, null);
                    body.Add(Return(new IrExpression.Null(Any)));
                }
                else
                    body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, $"{site}: missing writable field {slot.Member}"));
            }
            // spec: TS-FUNCTION-009(26). An erased result cannot
            // advertise a packed rest parameter as a fixed argument.
            else if (slot.Kind == IrShapeSlotKind.Get && fields[index].Type.Kind == IrTypeKind.Function &&
                owner.rest.Contains(fields[index].Type.Index) && owner.views[view].Member(slot.Member)?.Declared is
                    { Kind: IrTypeKind.Function } signature && !owner.rest.Contains(signature.Index))
                body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, $"{site}: incompatible rest function read"));
            else if (slot.Kind == IrShapeSlotKind.Get)
            {
                // spec: CMP-HIL-009(8). Plan a single table for both aliases.
                if (owner.readOnlyMaps.TryGetValue((view, slot.Member), out var map) &&
                    owner.TypeOf(map) is var expected && fields[index].Type is var actual && expected != actual)
                {
                    owner.ShareTableSlots(actual.NonNull(), expected.NonNull());
                    owner.sharedOutcome = true;
                }
                body.Add(Return(Fit(FieldRead(target, index, fields[index], site.ToString()), slot.Result)));
            }
            else if (fields[index].Type.Kind == IrTypeKind.Function && owner.rest.Contains(fields[index].Type.Index))
            {
                // spec: TS-FUNCTION-009(26). Check the packing convention
                // before the cast checks the replacement's signature.
                var field = fields[index];
                var proof = owner.RestEntry(field.Type.Index);
                var accepts = new IrExpression.HasType(args[0], proof);
                body.Add(IrCode.If(Not(accepts),
                    new IrStatement.Trap(TrapCode.TypeMismatch, $"{site}: unverified rest function replacement")));
                body.AddRange(FieldWrite(target, index, field, new IrExpression.Narrow(args[0], field.Type)));
            }
            else body.AddRange(FieldWrite(target, index, fields[index], Fit(args[0], fields[index].Type)));
            var at = owner.Reserve();
            owner.functions[at] = new(name, IrFunctionKind.Method, id, args.Length, [.. locals], slot.Result, [.. body]);
            return at;
        }
    }
}
