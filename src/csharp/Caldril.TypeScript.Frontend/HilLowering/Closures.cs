using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed record Environment(int Index, IrType Signature, List<Variable> Captures);
    private readonly Dictionary<Function, (int Slot, IrType Signature)> detached = [];
    private readonly Dictionary<Function, Environment> environments = [];
    private readonly Dictionary<IrType, IrType> cells = [];
    private readonly Dictionary<Function, int> declared = [];
    private readonly List<IrFieldValue> initial = [];
    private readonly HashSet<Function> closures = [];
    private readonly HashSet<Function> fieldCallbacks = [];
    private readonly Dictionary<Function, List<Variable>> captures = [];

    private readonly HashSet<Variable> turns = [];
    private readonly HashSet<Variable> forward = [];
    private readonly Dictionary<Variable, IrType> holders = [];

    // spec: TS-VALUE-011(21), TS-ASYNC-005(24). A callback used as
    // a value may need to supply undefined. A void type alone cannot
    // tell us that the function does not return anything else.
    private readonly HashSet<Function> undefinedResults = [];
    private static bool GivesUndefined(Function called) => Program.Walk(called.Body)
        .All(step => step.Kind != OpKind.Return || step.Operands is [] or [Operand.Constant { Kinds: Kinds.Undefined }]);

    // spec: CMP-HIL-013(1)
    private void FindClosures()
    {
        foreach (var f in program.Functions)
        {
            foreach (var loop in StepsOf(f).Where(op => op.Kind is OpKind.Loop or OpKind.ForEach))
                foreach (var step in Program.Walk(loop.Regions.SelectMany(r => r.Body)))
                    if (step.Kind == OpKind.Declare && step.Variable is { IsCaptured: true, Kind: not VariableKind.Var } v) turns.Add(v);
            captures[f] = [.. f.Captures];
            if (f.Captures.Count > 0) closures.Add(f);
        }
        foreach (var (inCode, op) in AllOps)
        {
            if (op.Kind == OpKind.Function) closures.Add(op.Function!);
            foreach (var code in op.Uses.OfType<Operand.Code>())
            {
                var f = code.Function;
                if (op.Kind == OpKind.Object && op.Parts.Any(p => p.Kind == PartKind.Member && p.Value == code))
                    fieldCallbacks.Add(f);
                if (op.Kind == OpKind.Return) ReturnedCallback(inCode, f);
                closures.Add(f);
                // spec: CMP-HIL-010(4,5), CMP-HIL-012(3). Choose the entry
                // once, before a closure escapes into any value slot. A
                // value-returning entry can also satisfy a discarding call.
                // Do not infer an absent result from a void view of a call.
                if (f.Kind is FunctionKind.Function or FunctionKind.Arrow && !f.IsAsync && !f.IsGenerator &&
                    f.Result.Only(Kinds.Undefined) &&
                    (op.Target is not Target.Value target || target.Held != code) &&
                    (op.Target is not (Target.Package or Target.Library) || !f.IsVoidArgument) &&
                    (GivesUndefined(f) || f.Body is [.., { Target: Target.Library, Result: { } effect },
                        { Kind: OpKind.Return, Operands: [var returned] }] && effect == returned &&
                        effect.Type.Only(Kinds.Undefined) &&
                        StepsOf(f).Count(s => s.Kind == OpKind.Return) == 1))
                    undefinedResults.Add(f);
            }
            foreach (var part in op.Parts)
                if (part is { Kind: PartKind.Getter or PartKind.Setter, Name: { } key }) accessorNames.Add(key);
            // Module bindings normally live in the state object. A for binding is local to a turn.
            foreach (var named in op.Uses.OfType<Operand.Named>()) PerTurn(inCode, named.Variable);
            PerTurn(inCode, op.Variable);
        }
        FindFunctionBindings();
        foreach (var f in closures)
            if (FixedTail(f) is { } tail) tupleBodies.Add((f, f.Parameters.Count - 1 + tail.Length));
        FindClassBodies();

        void PerTurn(Function inCode, Variable? v)
        {
            if (v is not { Owner.Kind: FunctionKind.Module } || !(v.IsPerTurn || turns.Contains(v))) return;
            for (var f = inCode; f is not null && f != v.Owner; f = f.Within)
            {
                if (!captures[f].Contains(v)) captures[f].Add(v);
                closures.Add(f);
            }
        }

        // A hoisted function can see a declaration that has not run yet.
        foreach (var f in program.Functions)
        {
            HashSet<Variable> seen = [.. f.Parameters];
            foreach (var op in StepsOf(f))
            {
                if (op.Kind == OpKind.Declare && op.Variable is { IsCaptured: true } binding &&
                    (binding.Owner.Kind != FunctionKind.Module || turns.Contains(binding)) &&
                    (binding.Kind == VariableKind.Var || binding.Kind == VariableKind.Let && !StartsWithValue(binding)))
                    forward.Add(binding);
                if (op.Kind == OpKind.Store) seen.Add(op.Variable!);
                if (op.Kind == OpKind.Function) CaptureBeforeWrite(op.Function!);
                if (op.Kind == OpKind.Class && classBodies.TryGetValue(op.Class!, out var methods))
                    foreach (var method in methods) CaptureBeforeWrite(method);
                foreach (var part in op.Parts)
                    if (part is { Kind: PartKind.Method or PartKind.Getter or PartKind.Setter, Value: Operand.Code code }) CaptureBeforeWrite(code.Function);
            }

            void CaptureBeforeWrite(Function made)
            {
                foreach (var v in captures[made])
                    if (v.Owner == f && v.Kind is not (VariableKind.This or VariableKind.Parameter) &&
                        !seen.Contains(v) && (f.Kind != FunctionKind.Module || turns.Contains(v))) forward.Add(v);
            }
        }
    }

    // spec: CMP-HIL-013(3)
    private IrType Holder(Variable variable)
    {
        if (holders.TryGetValue(variable, out var known)) return known;
        var type = AliasStorage(variable) ?? TypeOf(variable.Type);
        var id = classes.Count;
        // spec: VM-RELOC-008(2), TS-ASSIGN-014(1)
        // A declaration can run before its first value fits the storage.
        classes.Add(new($"<>binding{id}", null, [new(variable.Name, type) { AssignedFlag = 1 },
            new("set", IrType.Boolean), new("declared", IrType.Boolean)], [], IsCell: true));
        return holders[variable] = IrType.Of(id);
    }

    private IrType Cell(IrType value)
    {
        if (cells.TryGetValue(value, out var known)) return known;
        var index = classes.Count;
        classes.Add(new($"<>cell{index}", null, [new("value", value)], [], IsCell: true));
        return cells[value] = IrType.Of(index);
    }

    private bool Shared(Variable v) => v.IsCaptured && v.Changes && (v.Owner.Kind != FunctionKind.Module || v.IsPerTurn || turns.Contains(v));

    private IrType Captured(Variable v)
    {
        var type = v.Kind == VariableKind.This && v.Owner.IsStatic ? Signature([], IrType.Void) :
            v.Kind == VariableKind.This && NeedsReceiver(v.Owner) ? Any :
            v.Kind == VariableKind.This && v.Owner.Class is { } c && !v.Owner.IsStatic ? IrType.Of(ClassIndex(c)) :
            forwarded.TryGetValue(v, out var input) ? TypeOf(input) : AliasStorage(v) ?? TypeOf(v.Type);
        if (MethodReceiver(v)) return type.OrNull();
        return forward.Contains(v) ? Holder(v) : Shared(v) ? Cell(type) : type;
    }

    // spec: TS-LINK-014(8). Both instance and static methods can
    // pass an absent receiver to an arrow that outlives the call.
    private static bool MethodReceiver(Variable v) =>
        v is { Kind: VariableKind.This, Owner: { Class: not null, Kind: FunctionKind.Method } };

    private Environment EnvironmentOf(Function f)
    {
        if (environments.TryGetValue(f, out var known)) return known;
        if (f.Class is not null || f.Kind is not (FunctionKind.Function or FunctionKind.Arrow or FunctionKind.Method or FunctionKind.Getter or FunctionKind.Setter))
            throw new NotYetException("a method as a function");
        var signature = FunctionType(f);
        // spec: VM-LOAD-016(1). A literal method may take its
        // arguments through a wider property signature.
        // spec: CMP-HIL-011(2). A function selected from a record
        // needs the same payload projections as a literal method.
        if (f.Kind == FunctionKind.Method || fieldCallbacks.Contains(f))
            foreach (var input in signatures[signature.Index].Parameters)
                if (input.IsShape) RequireProjection(input, f.At);
        var bindings = captures[f];
        IrField[] layout = [.. bindings.Select((v, i) => new IrField(v.Name + i, Captured(v))),
            .. links[f].Select((target, i) => new IrField("link" + i, Binding(target)))];
        var index = classes.Count;
        classes.Add(new($"<>env{index}", null, [.. layout], [], ClosureBody: IndexOf(f)));
        return environments[f] = new(index, signature, bindings);
    }

    // A module function also used as a value has one closure per isolate.
    // Implicit library calls and source calls must use the same entry.
    private IrExpression.GetField ModuleClosure(Function called)
    {
        var env = EnvironmentOf(called);
        if (env.Captures.Count > 0 || !called.IsDeclared || called.Within?.Kind != FunctionKind.Module)
            throw new NotYetException("a function outside the block that made it");
        if (!declared.TryGetValue(called, out var slot))
            declared[called] = slot = InitialField(called.Name, new IrExpression.Closure(env.Index, [], env.Signature.Index));
        return new IrExpression.GetField(State, slot, env.Signature);
    }

    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<Function, IrLocal> made = [];
        private readonly Dictionary<Variable, IrLocal> shared = [];
        private readonly HashSet<Variable> initialized = [];
        private Environment? environment;

        private bool Shared(Variable v) => owner.Shared(v);

        // spec: TS-FUNCTION-012(26). The call still passes positions.
        // Only the body with a rest parameter allocates an arguments array.
        private void PackTuple(Variable parameter, Caldril.Shapes.Ty[] positions)
        {
            var type = owner.Parameter(parameter);
            if (!type.IsArray) throw new NotYetException("a rest parameter without an array type");
            var items = positions.Select(t => Local("argument", owner.TypeOf(t))).ToArray();
            var pack = variables[parameter] = Local(parameter.Name, type);
            var element = type.ElementType();
            body.Add(Set(pack, ArrayOf(element, [.. items.Select(item => Fit(Get(item), element))])));
        }

        private void StartForward()
        {
            StartBindings();
            foreach (var v in owner.forward.Where(v => v.Owner == function))
            {
                var holder = owner.Holder(v);
                var local = shared[v] = Local(v.Name, holder);
                if (!owner.turns.Contains(v)) body.Add(Set(local, new IrExpression.New(holder.Index, null, [])));
                initialized.Add(v);
            }
            foreach (var v in owner.StepsOf(function).Select(s => s.Variable).OfType<Variable>()
                .Where(v => v.Owner == function && v.Kind == VariableKind.Var).Distinct())
                Declare(v);
        }

        private IrExpression.GetField Capture(Variable variable)
        {
            if (function.Class is { IsMadeAnew: true } c &&
                Array.IndexOf(owner.classScopes[c].Variables, variable) is >= 0 and var at)
                return new IrExpression.GetField(InstanceScope(c), at, owner.Captured(variable));
            var slot = environment?.Captures.IndexOf(variable) ?? -1;
            if (slot < 0) throw new NotYetException("a variable outside the closure");
            return new IrExpression.GetField(Get(self!), slot, owner.Captured(variable));
        }

        private IrExpression CellOf(Variable v) => v.Owner != function ? Capture(v) :
            shared.TryGetValue(v, out var held) && initialized.Contains(v) ? Get(held) :
            throw new NotYetException("a variable captured before its first write");

        private void StartCell(Variable v, IrExpression value)
        {
            // spec: CMP-HIL-013(2). The declaring frame and every closure share one cell.
            var cell = owner.Cell(value.Type);
            value = Fit(value, owner.classes[cell.Index].Fields[0].Type);
            if (!shared.TryGetValue(v, out var local)) shared[v] = local = Local(v.Name, cell);
            body.Add(Set(local, new IrExpression.New(cell.Index, null, [value])));
            initialized.Add(v);
        }

        // spec: TS-CLASS-028(6). An arrow keeps the receiver from
        // the call. A detached method has undefined to pass on. Making
        // the arrow does not by itself read a property of the receiver.
        // spec: CMP-HIL-013(2)
        private IrExpression CaptureValue(Variable variable)
        {
            if (Shared(variable) || owner.forward.Contains(variable)) return CellOf(variable);
            if (!MethodReceiver(variable))
            {
                // spec: CMP-HIL-013(2). A closed closure stores an open
                // parameter in its declared carrier, including scalar boxing.
                var value = Read(variable);
                return value;
            }
            var type = owner.Captured(variable);
            return variable.Owner == function && environment is not null ?
                new IrExpression.Null(type) : Fit(Read(variable), type);
        }

        // spec: CMP-HIL-013(5)
        private void Make(Function called)
        {
            // spec: CMP-HIL-012(1), CMP-HIL-005(5). Choose the nullable
            // result slot before building a conditional's fresh arrow.
            // Every path returns the same absence. Keep the entry's arity.
            if (called is { Kind: FunctionKind.Arrow, IsGenerator: false, IsAsync: false,
                    Body: [{ Kind: OpKind.Return, Operands: [Operand.Constant { Kinds: Kinds.Null }] }] } &&
                given.TryPeek(out var join) && join?.Type.Kind == IrTypeKind.Function &&
                owner.signatures[join.Type.Index].Result is { IsNullable: true } result &&
                !owner.ContainsParameter(result) && !owner.environments.ContainsKey(called) &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(new Operand.Code(called))).ToArray() is
                    [{ Kind: OpKind.Give }])
                owner.resultsOf.TryAdd(called, result);
            var env = owner.EnvironmentOf(called);
            var local = made[called] = Local(called.Name, env.Signature);
            var values = env.Captures.Select(CaptureValue);
            body.Add(Set(local, new IrExpression.Closure(env.Index, [.. values, .. owner.links[called].Select(FunctionSlot)], env.Signature.Index)));
            if (owner.linked.Contains(called))
            {
                var slot = FunctionSlot(called);
                body.AddRange(FieldWrite(slot, 0, owner.classes[slot.Type.Index].Fields[0], Get(local)));
            }
        }

        private IrExpression Closure(Function called)
        {
            if (made.TryGetValue(called, out var local)) return Get(local);
            if (owner.linked.Contains(called))
            {
                var binding = FunctionSlot(called);
                return FieldRead(binding, 0, owner.classes[binding.Type.Index].Fields[0], here.ToString());
            }
            return owner.ModuleClosure(called);
        }

        // spec: TS-FUNCTION-012(11). A factory can return the instance
        // itself. Its class supplies the witness at the call's result type.
        private bool ResultView(IrType result, int view)
        {
            if (result.Kind != IrTypeKind.Class || owner.classes[result.Index] is null ||
                !owner.HasMembers(result.Index, owner.views[view])) return false;
            owner.Converts(result, IrType.ShapeOf(view), here);
            return true;
        }

        // A closure that actually packs these arguments observes their
        // count, even after conversion to an ordinary function signature.
        private bool PacksTuple(IrType type) => owner.tupleBodies.Exists(candidate =>
            candidate.Count == owner.signatures[type.Index].Parameters.Length &&
            FunctionVariance.CallableThrough(owner.signatures, owner.FunctionType(candidate.Body).Index, type.Index,
                new(owner.Derives, (a, b) => owner.views[a].Key == owner.views[b].Key,
                    ListsResultShape: static (_, _) => true, ConstructedClass: i => owner.applications[i].Class)));

        // spec: VM-EXEC-017(6). Preserve identity, even when the
        // callee needs boxed inputs or the caller expects a boxed result.
        // spec: CMP-HIL-010(4)
        private bool CallableAs(IrType from, IrType place, bool publish = false) =>
            from.Kind == IrTypeKind.Function && place.Kind == IrTypeKind.Function &&
            (!from.IsNullable || place.IsNullable) &&
            (owner.rest.Contains(from.Index) == owner.rest.Contains(place.Index) &&
                    (!owner.rest.Contains(from.Index) || owner.signatures[from.Index].Parameters.Length == owner.signatures[place.Index].Parameters.Length) ||
                owner.rest.Contains(from.Index) && owner.signatures[place.Index].Parameters.Length < owner.signatures[from.Index].Parameters.Length ||
                !owner.rest.Contains(from.Index) && owner.signatures[from.Index].Parameters.Length < owner.signatures[place.Index].Parameters.Length) &&
            (owner.signatures[from.Index].Parameters.Length == owner.signatures[place.Index].Parameters.Length || !PacksTuple(from)) &&
            FunctionVariance.CallableThrough(owner.signatures, from.Index, place.Index,
                new(owner.Derives, (a, b) => owner.views[a].Key == owner.views[b].Key,
                    ListsResultShape: publish ? ResultView : null, ConstructedClass: i => owner.applications[i].Class));

        // spec: VM-EXEC-017(6). A method read does not bind this.
        // Class evaluations that can repeat are already refused by ClassIndex.
        private IrExpression? MethodValue(Op op, IrType expected)
        {
            if (op.Operands is not [var source]) return null;
            var named = Resolve(source) switch
            {
                Operand.Made made => made.Class,
                Operand.Named { Variable.Kind: VariableKind.This } when function.IsStatic => StaticReceiver,
                _ => null,
            };
            if (named != null)
            {
                RequireClass(named);
                for (var c = named; c != null; c = owner.Parent(c))
                    if (c.Functions.Find(f => f.IsStatic && f.Kind == FunctionKind.Method && f.Member == op.Name) is { } method)
                        return Declaration(method, expected);
                return null;
            }
            var receiver = Receiver(source);
            if (receiver.Type.Kind is not (IrTypeKind.Class or IrTypeKind.Shape) || op.Name == null) return null;
            // spec: VM-EXEC-017(4). The method's entry takes its own rest list. Overloads that place the list elsewhere do not describe it.
            if (receiver.Type.Kind == IrTypeKind.Class && expected.Kind == IrTypeKind.Function && owner.rest.Contains(expected.Index))
                for (var c = owner.indices.FirstOrDefault(pair => pair.Value == receiver.Type.Index).Key; c != null; c = owner.Parent(c))
                    if (c.Functions.Find(f => !f.IsStatic && f.Kind == FunctionKind.Method && f.Member == op.Name) is { } declared)
                    {
                        if (owner.FunctionType(declared) is { Kind: IrTypeKind.Function } actual && owner.rest.Contains(actual.Index) &&
                            owner.signatures[actual.Index].Parameters.Length != owner.signatures[expected.Index].Parameters.Length)
                            throw new NotYetException("a function signature needing an adapter");
                        break;
                    }
            var view = owner.MethodProperty(op.Name, expected);
            var instance = owner.Project(Fit(receiver, Any), view, here);
            var read = Fit(new IrExpression.ShapeGet(instance, op.Name, Any), expected);
            // spec: TS-FUNCTION-009(13). A user override has its own
            // method witness. Built-in Error methods have no source body.
            if (op.Name == "toString" && receiver.Type.Kind == IrTypeKind.Class && owner.ErrorInstance(receiver.Type.Index))
                return Cond(new IrExpression.HasType(Fit(receiver, Any), view), read, Fit(ErrorMethod(), expected));
            return read;
        }

        // The table selects the declaration, including an override.
        // Inherited entries share the closure with their base.
        private IrExpression Declaration(Function f, IrType expected)
        {
            if (!owner.detached.TryGetValue(f, out var known))
            {
                if (owner.captures[f].Count != 0)
                    throw new NotYetException("a detached method with captures");
                var signature = owner.FunctionType(f);
                var id = owner.Reserve();
                var env = owner.classes.Count;
                owner.classes.Add(new($"<>method{id}", null, [], [], ClosureBody: id));
                var slot = owner.InitialField($"<>method{id}", new IrExpression.Closure(env, [], signature.Index));
                owner.detached[f] = known = (slot, signature);
                var lower = new FunctionLowering(owner, f) { environment = new(env, signature, []) };
                owner.functions[id] = lower.Lower() with { Name = $"<>method{id}.{f.Name}" };
                if (f is { IsStatic: false, Kind: FunctionKind.Method, Class: not null })
                    new FunctionLowering(owner, f).AddReceiverEntry(env);
            }
            return Fit(new IrExpression.GetField(State, known.Slot, known.Signature), expected);
        }

        // spec: VM-EXEC-017(4). HIL has evaluated the items and
        // snapshotted each spread in source order. Consume all of them,
        // including a suffix the closure will drop. Rest is always fresh.
        private IrExpression SpreadCall(Op op, IrExpression? callee, Function? direct = null)
        {
            var type = callee?.Type ?? owner.FunctionType(direct!);
            if (type.Kind != IrTypeKind.Function || type.IsNullable ||
                op.Parts.Any(p => p.Kind is not (PartKind.Item or PartKind.Spread)))
                throw new NotYetException("a spread argument");
            var signature = owner.signatures[type.Index];
            var rest = owner.rest.Contains(type.Index);
            var count = signature.Parameters.Length - (rest ? 1 : 0);
            if (!rest && PacksTuple(type) &&
                (op.Parts.Any(p => p.Kind == PartKind.Spread && p.Positions == null) ||
                    op.Parts.Sum(p => p.Kind == PartKind.Spread ? p.Positions!.Count : 1) != count))
                throw new NotYetException("a spread of unknown length into a fixed tuple");
            var pack = Gather(op, IrType.ArrayOf(Any));
            var args = Unpack(pack, signature.Parameters, rest, direct == null ? null : i => ReadsArgument(direct, i, true));
            if (callee != null) return Apply(callee, args, spread: pack);
            if (direct!.Class != null && !direct.IsStatic)
                args = [Fit(Value(op.Operands[0]), IrType.Of(owner.ClassIndex(direct.Class))), .. args];
            return new IrExpression.Call(new IrCallee.Function(owner.IndexOf(direct)), [.. args], signature.Result);
        }

        private IrExpression.CallValue PreparedCall(IrExpression callee, IrExpression[] args, bool packed, Function? known)
        {
            if (callee.Type.Kind != IrTypeKind.Function || callee.Type.IsNullable) throw new NotYetException("a call without a function signature");
            var signature = owner.signatures[callee.Type.Index];
            if (!packed && owner.rest.Contains(callee.Type.Index))
            {
                var at = signature.Parameters.Length - 1;
                if (!signature.Parameters[at].IsArray) throw new NotYetException("a rest parameter without an array type");
                var element = signature.Parameters[at].ElementType();
                args = [.. args.Take(at), .. Enumerable.Repeat<IrExpression>(new IrExpression.Null(Any), Math.Max(0, at - args.Length)),
                    ArrayOf(element, [.. args.Skip(at).Select(a => Fit(a, element))])];
            }
            if (!owner.rest.Contains(callee.Type.Index) && args.Length != signature.Parameters.Length &&
                PacksTuple(callee.Type))
            {
                // Two unrelated closures can
                // share the exposed signature. Only pad a field call after
                // checking the actual closure does not pack those positions.
                if (!fieldDispatch || args.Length >= signature.Parameters.Length)
                    throw new NotYetException("a different argument count at a fixed tuple call");
                var held = Local("optional", callee.Type);
                var plain = new IrExpression.HasType(Fit(Get(held), Any), owner.OrdinaryEntry());
                callee = new IrExpression.Let(held, callee, Cond(plain, Get(held),
                    new IrExpression.Trap(callee.Type, Caldril.Bytecode.TrapCode.TypeMismatch, $"{here}: expected optional parameters")));
            }
            if (args.Length < signature.Parameters.Length)
            {
                // A default can be hidden behind a signature with the
                // parameter's body type. Pass undefined to the real entry.
                var through = owner.Signature([.. signature.Parameters.Select((p, i) =>
                    i >= args.Length && !p.IsNullable ? Any : p)], signature.Result, owner.rest.Contains(callee.Type.Index));
                if (CallableAs(callee.Type, through))
                {
                    callee = Fit(callee, through);
                    signature = owner.signatures[through.Index];
                }
                args = [.. args, .. Enumerable.Repeat<IrExpression>(new IrExpression.Null(Any), signature.Parameters.Length - args.Length)];
            }
            return new IrExpression.CallValue(callee, [.. signature.Parameters.Select((type, i) => Fit(args[i], type,
                type.IsArray && args[i].Type != type && known != null && i < known.Parameters.Count &&
                !known.Parameters[i].IsRest && ReadsOnly(known.Parameters[i])))], signature.Result);
        }
    }
}
