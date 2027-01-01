using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<string, Class> byName = new(StringComparer.Ordinal);
    private readonly Dictionary<Class, int> indices = [];
    // The emitted name is local to its source file. Keep the display
    // name on the class index so equal names in other modules and
    // synthetic record layouts cannot supply it by accident.
    private readonly Dictionary<int, string> classLabels = [];
    private string ClassLabel(int index) => classLabels.GetValueOrDefault(index, "");
    private readonly Dictionary<int, List<Function>> slots = [];
    private readonly Dictionary<(Class, string), int> statics = [];
    private readonly Dictionary<Class, int> ready = [];
    private readonly HashSet<Class> bases = [];
    private readonly Dictionary<int, HashSet<string>> nonPublic = [];

    private Class? Parent(Class c) => errorBases.ContainsKey(c) ? null : c.Base switch
    {
        null => null,
        Operand.Made made => made.Class,
        Operand.Named local when localNames.TryGetValue(local.Variable, out var declared) => declared,
        Operand.Named alias when aliases.TryGetValue(alias.Variable, out var known) => known,
        Operand.Temp when qualifiedBases.TryGetValue(c, out var parent) => parent,
        _ => throw new NotYetException("a base class known only at run time"),
    };

    private bool Derives(int child, int parent)
    {
        for (int? at = child; at is { } index; at = classes[index].Base)
            if (index == parent) return true;
        return false;
    }

    // spec: TS-CLASS-013(7). Number the whole base chain before
    // looking at fields. A base can hold a value of a derived type.
    // Only the inheritance edges impose an order on the layouts.
    private readonly Queue<(Class Code, int Index, int? Parent)> layouts = [];
    private bool layingOut;

    private int ClassIndex(Class c)
    {
        var index = ReserveClass(c);
        if (layingOut || layouts.Count == 0) return index;
        layingOut = true;
        try
        {
            while (layouts.TryDequeue(out var item))
                LayoutClass(item.Code, item.Index, item.Parent);
        }
        finally { layingOut = false; }
        return index;
    }

    private int ReserveClass(Class c)
    {
        if (indices.TryGetValue(c, out var known)) return known;
        if (runtimeFiles.TryGetValue(c.File, out var origin) && origin.Classes.Contains(c))
        {
            if (origin.File == Caldril.TypeScript.Runtime.RuntimeModule.Identity + "/errors.ts") return ErrorClass(c.Called);
            if (origin.File == Caldril.TypeScript.Runtime.RuntimeModule.Identity + "/date.ts" && c.Called == "DateValue") return DateType().Index;
            if (origin.File == Caldril.TypeScript.Runtime.RuntimeModule.Identity + "/regexp.ts")
                return c.Called == "RegexIndicesValue" ? IndicesClass().Index : RegexClass(c.Called == "RegexMatchValue").Index;
        }
        reachable.Reach(c.File);
        if (!bases.Add(c)) throw new NotYetException("a cycle of base classes");
        // spec: CMP-HIL-001(2). A rejected base must not look like a cycle at the next use.
        int? parent;
        try
        {
            parent = errorBases.TryGetValue(c, out var error) ? ErrorClass(error) : Parent(c) is { } b ? ReserveClass(b) : null;
        }
        finally { bases.Remove(c); }
        if (c.Fields.Any(f => f.Key is not null && (c.IsMadeAnew || f.IsAccessor)) || c.Functions.Any(f => f.Key is not null && c.IsMadeAnew))
            throw new NotYetException("a computed class member");
        var index = indices[c] = classes.Count;
        classLabels.Add(index, c.Called.Length == 0 ? "class " : c.Called + " ");
        classes.Add(null!);
        ready[c] = fields.Count;
        fields.Add(new("<>class" + index, IrType.Boolean));
        layouts.Enqueue((c, index, parent));
        return index;
    }

    // spec: TS-CLASS-008(5). Abstract fields reserve a slot but
    // enter the enumeration order only at the first concrete definition.
    private readonly Dictionary<int, List<string>> definitionOrders = [];

    private void LayoutClass(Class c, int index, int? parent)
    {
        List<IrField> layout = parent is { } p ? [.. classes[p].Fields] : [];
        if (parent is { } inherited)
            for (int i = 0; i < layout.Count; i++)
                if (autoFields.Contains((inherited, i))) autoFields.Add((index, i));
        var complete = CompleteFields(c);
        List<string>? order = null;
        if (parent is { } baseId && definitionOrders.TryGetValue(baseId, out var inheritedOrder))
            order = [.. inheritedOrder];
        else if (c.Fields.Exists(f => f.IsAbstract))
            order = layout.Select(f => f.Name).ToList();
        if (order != null) definitionOrders[index] = order;
        var hidden = new HashSet<string>(c.NonPublicMembers, StringComparer.Ordinal);
        if (parent is { } parentIndex && nonPublic.TryGetValue(parentIndex, out var inheritedNames))
            hidden.UnionWith(inheritedNames);
        if (hidden.Count != 0) nonPublic.Add(index, hidden);
        foreach (var field in c.Fields)
        {
            if (c.IsMadeAnew && field.IsStatic) continue;
            var type = !field.IsStatic && accessorFields.Contains((c.Name, field.Name)) ? Any : TypeOf(field.Type);
            var list = field.IsStatic ? fields : layout;
            var name = field.Key is Operand.MemberKey key && field.Name == "[computed]" ? ComputedName(key) :
                field.IsStatic ? c.Name + "." + field.Name : FieldName(field.Name, c);
            if (order != null && !field.IsStatic && !field.IsAbstract && !order.Contains(name)) order.Add(name);
            if (!field.IsStatic && list.Exists(f => f.Name == name))
            {
                // spec: TS-CLASS-013(7). There is one slot through
                // both views. Store at the base type and check each
                // narrower read where the derived type is relied on.
                if (!field.IsAccessor) continue;
                name = HiddenName(c.Name + ".#accessor" + list.Count);
            }
            if (!field.IsStatic && field.IsAccessor)
            {
                autoBacking[(c, field.Name)] = list.Count;
                autoFields.Add((index, list.Count));
            }
            if (field.IsStatic && field.Key is Operand.MemberKey computed) staticKeys[computed] = list.Count;
            else if (field.IsStatic) statics[(c, field.Name)] = list.Count;
            var storage = new IrField(name, type)
            {
                AssignedFlag = complete ? null : list.Count + 1,
                DisplayName = !field.IsStatic && field.Name.StartsWith('#') ? field.Name : null,
            };
            if (!field.IsStatic)
            {
                if (project?.Debug == true && project.FieldTypes.TryGetValue((c, field.Name, false), out var written))
                    writtenFields.Add(storage, written);
                if (field.Key is Operand.MemberKey member && field.Name == "[computed]")
                {
                    if (ConstantKey(member) == null) computedFields.Add(storage, member);
                }
                else if (field.Name.StartsWith("[Symbol.", StringComparison.Ordinal)) symbolFields.Add(storage);
                else if (field.Name.StartsWith('#') || field.IsAccessor && field.Name != name) hiddenFields.Add(storage);
            }
            list.Add(storage);
            if (complete) continue;
            list.Add(new("<>set" + list.Count, IrType.Boolean));
        }
        if (c.IsMadeAnew) AddClassScope(c, layout);
        else if (Parent(c) is { IsMadeAnew: true } local)
        {
            baseScopes[c] = fields.Count;
            fields.Add(new("<>base" + index, classScopes[local].Type));
        }
        var methods = slots[index] = parent is { } above ? [.. slots[above]] : [];
        // spec: TS-CLASS-010(5)
        // Keep a slot for an abstract declaration. The first concrete
        // implementation and all later overrides use the usual table.
        var entries = c.Functions.Concat(Contracts(c)).Concat(AccessorMethods(c)).Concat(MissingAccessors(c, methods));
        foreach (var f in entries.Where(f => !f.IsStatic && f.Kind != FunctionKind.Constructor))
        {
            var slot = f.Member is null ? -1 : methods.FindIndex(m => m.Kind == f.Kind && m.Member == f.Member && !m.Member!.StartsWith('#'));
            if (slot < 0) methods.Add(f);
            else methods[slot] = f;
        }
        var inheritsError = parent is { } root && ErrorInstance(root);
        classes[index] = new(SourceName(c.File, c.Name), parent, [.. layout], []) { Namespace = [c.File] };
        if (inheritsError)
            classes[index] = classes[index] with { VTable = [ErrorTextSlot(index, methods)] };
        BindOverrides(index, methods, inheritsError ? 1 : 0);
    }

    private string FieldName(string name, Class? c) =>
        name.StartsWith('#') && c is not null ? HiddenName(c.Name + "." + name) : name;

    private HashSet<string>? declaredNames;

    private string HiddenName(string name)
    {
        declaredNames ??= byName.Values.SelectMany(c => c.Fields).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        while (declaredNames.Contains(name)) name = "." + name;
        return name;
    }

    private sealed partial class FunctionLowering
    {
        private IrLocal? self;

        // spec: CMP-HIL-014(2)
        private void ClassStep(Op op)
        {
            var c = op.Class!;
            owner.classSites[c] = op.At;
            ClassKeys(op, c);
            if (c.Base is Operand.Named name && (owner.aliases.ContainsKey(name.Variable) || owner.errorBases.ContainsKey(c)))
                body.Add(Do(Read(name.Variable)));
            // spec: TS-INIT-003(4). Evaluating extends reads the base.
            if (owner.Parent(c) is { IsMadeAnew: false } parent) RequireClass(parent);
            owner.ClassIndex(c);
            if (c.IsMadeAnew) { LocalClass(op, c); return; }
            SaveBase(c);
            body.Add(new IrStatement.SetField(State, owner.ready[c], True));
            if (op.Target is Target.One start) body.Add(Do(Invoke(start.Function, null, [])));
        }

        private HashSet<Class>? readyHere;

        private void RequireClass(Class c)
        {
            if (readyHere?.Contains(c) == true) return;
            owner.ClassIndex(c);
            // spec: RMOD-SECTIONS-012(2). A published entry has no caller position.
            var name = owner.SourceName(c.File, c.Name);
            var message = here.File == null ? $"FirstValue before construction of {name}" : $"{here}: FirstValue of class {name}";
            body.Add(IrCode.If(Not(new IrExpression.GetField(State, owner.ready[c], IrType.Boolean)),
                new IrStatement.Trap(TrapCode.NullDeref, message)));
        }

        private void Construct(Op op)
        {
            if (op.Target is Target.Library { Name: "RegExp" })
            {
                Gives(op, NewRegex(Arguments(op)));
                return;
            }
            Class? c;
            if (op.Operands is [var source] && op.Target is not Target.Library)
            {
                if (owner.LibraryAlias(function, source) == "Date")
                {
                    body.Add(Do(Value(source)));
                    Gives(op, NewDate(Arguments(op)));
                    return;
                }
                c = NamedClass(source);
                if (c is null)
                {
                    Gives(op, ConstructFrom(op, source));
                    return;
                }
            }
            else if (op.Target is not Target.OneOf target || !owner.byName.TryGetValue(target.Method, out c))
                throw new NotYetException(op.Target is Target.Library library ? $"new {library.Name}" : "a constructor as a value");
            var index = owner.ClassIndex(c);
            RequireClass(c);
            var instance = Local("instance", IrType.Of(index));
            body.Add(Set(instance, new IrExpression.InitializeObject(index, [.. InstanceScopes(c)])));
            var spread = SpreadArguments(op);
            Initialize(c, Get(instance), spread is null ? Arguments(op) : [], spread);
            Gives(op, Get(instance));
        }

        // spec: CMP-HIL-014(6)
        private void Initialize(Class c, IrExpression instance, IrExpression[] arguments, IrExpression? spread = null)
        {
            var constructor = c.Functions.Find(f => f.Kind == FunctionKind.Constructor);
            if (owner.Parent(c) is { } parent)
            {
                if (constructor is null) Initialize(parent, instance, arguments, spread);
                // An explicit super call runs the fields after its base returns.
            }
            if (constructor is null && owner.errorBases.TryGetValue(c, out var error)) ErrorBase(error, instance, arguments, spread);
            if (constructor is null || c.Base is null) InitializeFields(c, instance);
            if (constructor is not null) body.Add(Do(Invoke(constructor, instance, arguments, spread: spread)));
        }

        // @caldril-difference TSD-058, @caldril-difference TSD-101. A derived field
        // without an initializer can replace a value set by the base constructor.
        private void InitializeFields(Class c, IrExpression instance)
        {
            if (!c.CallsFields && !owner.parameterRecords.Contains(c) &&
                owner.program.Functions.FirstOrDefault(f => f.Class == c && f.Kind == FunctionKind.Fields) is { } init)
                body.Add(Do(Invoke(init, instance, [])));
        }

        private void Super(Op op)
        {
            var c = function.Class!;
            var spread = SpreadArguments(op);
            if (owner.errorBases.TryGetValue(c, out var error)) ErrorBase(error, Get(self!), spread is null ? Arguments(op) : [], spread);
            else Initialize(owner.Parent(c) ?? throw new NotYetException("super without a base"), Get(self!), spread is null ? Arguments(op) : [], spread);
            InitializeFields(c, Get(self!));
        }

        private IrExpression[] Arguments(Op op) => op.Kind == OpKind.CallTagged ? TaggedArguments(op) :
            op.Parts.All(p => p.Kind == PartKind.Item) ? [.. op.Parts.Select(p => Argument(p.Value))] : FixedArguments(op);

        // spec: TS-COLLECTION-001(47). Check the current value at
        // the parameter if a test shares its earlier narrowing.
        private IrExpression Argument(Operand item) =>
            wider.Contains(item) ? Inspect(item) : Value(item);

        private bool ReadsArgument(Function called, int i, bool slotIsFixed)
        {
            var parameter = called.Parameters[i];
            if (parameter.IsRest)
                return slotIsFixed && !parameter.Changes && ReadsOnly(called, new Operand.Named(parameter), restItems: true);
            return slotIsFixed ? ReadsOnly(parameter) : ReadsSlot(called, i);
        }

        private IrExpression[] Passed(Function called, IrExpression[] args, bool slotIsFixed)
        {
            return [.. called.Parameters.Select((p, i) =>
            {
                var place = owner.Parameter(p);
                if (!p.IsRest)
                {
                    var arg = i < args.Length ? args[i] : new IrExpression.Null(Any);
                    return Fit(arg, place, place.IsArray && arg.Type != place &&
                        ReadsArgument(called, i, slotIsFixed));
                }
                if (!place.IsArray) throw new NotYetException("a rest parameter without an array type");
                var item = place.ElementType();
                var readItems = item.IsArray && ReadsArgument(called, i, slotIsFixed);
                return ArrayOf(item, [.. args.Skip(i).Select(a => Fit(a, item, readItems))]);
            })];
        }

        private IrExpression.Call Invoke(Function called, IrExpression? receiver, IrExpression[] arguments, int? slot = null, Class? through = null, IrExpression? spread = null, bool optionalResult = false)
        {
            var id = slot is { } position
                ? owner.CalledSlot(receiver!.Type.Index, position + (owner.ErrorInstance(receiver.Type.Index) ? 1 : 0))
                : owner.IndexOf(called, through, optionalResult);
            IrCallee target = slot is { } at ? new IrCallee.Virtual(receiver!.Type.Index, at + (owner.ErrorInstance(receiver.Type.Index) ? 1 : 0), id) : new IrCallee.Function(id);
            List<IrExpression> args = [];
            if (called is { IsStatic: true, Class: { IsMadeAnew: true } local }) args.Add(BaseScope(through ?? local, local));
            else if (receiver is not null) args.Add(slot is null ? Fit(receiver, IrType.Of(owner.ClassIndex(called.Class!))) : receiver);
            args.AddRange(spread is null ? Passed(called, arguments, slot is null) :
                Unpack(spread, called.Parameters.Select(owner.Parameter).ToArray(), called.Parameters.LastOrDefault()?.IsRest == true,
                    i => ReadsArgument(called, i, slot is null)));
            return new IrExpression.Call(target, [.. args], owner.Result(called));
        }

        private void Method(Op op)
        {
            var kind = op.Kind switch { OpKind.ReadAccessor => FunctionKind.Getter, OpKind.WriteAccessor => FunctionKind.Setter, _ => FunctionKind.Method };
            var spread = SpreadArguments(op);
            var args = kind == FunctionKind.Setter ? [Value(op.Operands[1])] : spread is null ? Arguments(op) : [];
            var first = op.Target is Target.OneOf { Functions: [var selected, ..] } ? selected : null;
            if (first?.IsStatic == true && (op.Operands[0] is Operand.Made or Operand.Named { Variable.Kind: VariableKind.This } ||
                op.Operands[0].TypeOf.Shape?.Value.Arms.Contains(Caldril.Shapes.Ty.Function) == true || Resolve(op.Operands[0]) is Operand.Made))
            {
                if (NamedClass(op.Operands[0]) is not { } at)
                {
                    Gives(op, kind is FunctionKind.Getter or FunctionKind.Setter
                        ? StaticField(op, Receiver(op.Operands[0])) : StaticCall(op, args, spread));
                    return;
                }
                if (kind != FunctionKind.Method && op.Detail != "super")
                {
                    Member(op);
                    return;
                }
                RequireClass(at);
                var method = first;
                if (op.Detail != "super")
                    for (var c = at; c is not null; c = owner.Parent(c))
                        if (c.Functions.Find(f => f.IsStatic && f.Kind == kind && f.Member == op.Name) is { } own) { method = own; break; }
                Gives(op, Invoke(method, null, args, through: at, spread: spread));
                return;
            }
            var receiver = Receiver(op.Operands[0]);
            // spec: TS-OBJECT-002(15). A generic receiver can have a
            // primitive representation after the call is specialized.
            if (kind == FunctionKind.Method && op.Name == "toString" && op.Parts.Count == 0 &&
                receiver.Type.Kind is IrTypeKind.String or IrTypeKind.Number or IrTypeKind.Boolean)
            {
                Gives(op, TextOf(receiver));
                return;
            }
            // spec: TS-SYNTAX-014(13). A getter and a data field
            // on different alternatives share a property in the view.
            // spec: TS-TOKEN-004(10). The key read chose the method
            // by symbol identity. A declaration slot knows only its base.
            if (kind == FunctionKind.Method && first?.Key != null && op.Detail != "super" &&
                op.Held is Operand.Temp selectedRead && results.TryGetValue(selectedRead.Id, out var selectedMethod) &&
                selectedMethod.Type.Kind == IrTypeKind.Function)
            {
                Gives(op, WithReceiver(receiver, Fit(selectedMethod, selectedMethod.Type.NonNull()), args, spread));
                return;
            }
            if (kind != FunctionKind.Method && (receiver.Type.IsShape ||
                receiver.Type.Kind == IrTypeKind.Class && owner.classes[receiver.Type.Index].IsLiteral))
            {
                Member(op);
                return;
            }
            if (receiver.Type.IsShape)
            {
                // spec: TS-STATIC-010(6). A mapped type can expose
                // a method as a function property. Use the actual field.
                if (owner.views[receiver.Type.Index].Member(op.Name!) is
                    { Kind: IrShapeMemberKind.Property, Declared: { Kind: IrTypeKind.Function } fieldType } propertyMember)
                {
                    var fn = new IrExpression.ShapeGet(receiver, op.Name!, propertyMember.Type);
                    Gives(op, WithReceiver(receiver, Fit(fn, fieldType.NonNull()), args, spread));
                    return;
                }
                if (spread is not null)
                {
                    var member = owner.views[receiver.Type.Index].Member(op.Name!) ??
                        throw new NotYetException("a spread without a method signature");
                    args = Unpack(spread, member.Parameters, false);
                }
                Gives(op, CallMember(receiver, op.Name!, args));
                return;
            }
            if (op.Detail == "super" && first is not null) { Gives(op, Invoke(first, receiver, args, spread: spread)); return; }
            if (receiver.Type.Kind == IrTypeKind.Class && owner.classes[receiver.Type.Index].IsLiteral)
            {
                if (op.Held is Operand.Temp held && results.TryGetValue(held.Id, out var known))
                {
                    Gives(op, WithReceiver(receiver, Declared(known), args, spread));
                    return;
                }
                var layout = owner.classes[receiver.Type.Index].Fields;
                var index = Array.FindIndex(layout.ToArray(), f => f.Name == op.Name);
                if (index < 0) throw new NotYetException("a call without a literal member");
                var callee = new IrExpression.GetField(receiver, index, layout[index].Type);
                Gives(op, WithReceiver(receiver, Declared(callee), args, spread));
                return;

                // spec: TS-VALUE-011(21). A field that can be given another
                // function holds any. Check what it holds at the call.
                IrExpression Declared(IrExpression value)
                {
                    if (value.Type.Kind != IrTypeKind.Object) return Fit(value, value.Type.NonNull());
                    if (op.Held?.TypeOf.Shape?.Value.Arms.OfType<Hil.HilShapes.Callable>().ToArray() is [var called])
                        return Fit(value, owner.TypeOf(called));
                    return first is null ? value : Fit(value, owner.FunctionType(first));
                }
            }
            // spec: TS-SYNTAX-014(13). An accessor on a union is
            // selected by the object, including an inherited override.
            if (receiver.Type.Kind == IrTypeKind.Object && op.Name is { } property &&
                kind is FunctionKind.Getter or FunctionKind.Setter)
            {
                // spec: TS-PATTERN-010(19). A missing getter can
                // select a default before the first typed use.
                if (kind == FunctionKind.Getter)
                    Gives(op, KeyCall(KeyAction.Read, receiver, Text(property)),
                        keepStorage: TestedBeforeUse(op.Result!) && Observed(op));
                else body.Add(IrCode.If(Not(KeyCall(KeyAction.Write, receiver, Text(property), args[0])),
                    new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected a setter for {property}")));
                return;
            }
            if (kind == FunctionKind.Method && receiver.Type.Kind == IrTypeKind.Object && op.Name is { } name && spread == null)
            {
                if (BuiltinUnion(op, receiver, name, args)) return;
                var view = owner.UnionCall(name, args.Length);
                var callMember = Through(owner.Project(receiver, view, here), name, args);
                Gives(op, callMember);
                return;
            }
            if (receiver.Type.Kind != IrTypeKind.Class || !owner.slots.TryGetValue(receiver.Type.Index, out var methods))
                throw new NotYetException("a method on another kind of value");
            if (kind == FunctionKind.Getter && first?.Key == null && ObserveGetter(op, receiver, op.Name!)) return;
            var slot = first?.Key is not null ? methods.IndexOf(first) : methods.FindIndex(m => m.Kind == kind && m.Member == op.Name && (op.Class is null || m.Class == op.Class));
            if (slot < 0 && kind == FunctionKind.Method && CallOptional(op, receiver, args, spread)) return;
            if (slot < 0) throw new NotYetException("a method without a slot");
            Gives(op, Invoke(methods[slot], receiver, args, owner.virtualSlots[receiver.Type.Index][slot], spread: spread));
        }
    }
}
