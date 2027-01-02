using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // A single narrowing can supply both the test and its successful arm.
        // Keep the evaluated source until the arm actually asks for a number,
        // a string or another more specific type.
        private readonly Dictionary<int, IrType> deferred = [];
        private readonly HashSet<Operand> textChoices = [];

        private IrExpression Inspect(Operand source) =>
            source is Operand.Temp item && deferred.ContainsKey(item.Id) ? results[item.Id] : Value(source);

        private static bool ReturnsUndefined(Target? target) =>
            target is Target.One { Function: var called } && GivesUndefined(called);

        // spec: TS-ASYNC-001(40). A function literal passed only to
        // Promise receives our own resolve and reject. Both give undefined.
        private bool ResolverCall(Target? target)
        {
            if (target is not Target.Value { Held: Operand.Named { Variable: { Changes: false } parameter } } ||
                !parameter.Owner.Parameters.Contains(parameter)) return false;
            var executor = new Operand.Code(parameter.Owner);
            var uses = owner.AllOps.Where(pair => pair.Op.Uses.Contains(executor)).Select(pair => pair.Op);
            return uses.ToArray() is [{ Kind: OpKind.New, Target: Target.Library { Name: "Promise" },
                Parts: [{ Value: var argument }] }] && argument == executor;
        }

        // An optional call can give its result to a chain whose whole
        // value is discarded. The call still has to run.
        private bool Discarded(Operand.Temp result)
        {
            foreach (var use in owner.Consumers(function, result))
            {
                // spec: TS-FUNCTION-009(26). A void return discards the
                // value too. Async adoption would still observe it.
                if (use.Kind == OpKind.Return && (Returned == IrType.Void || owner.ignoredResults.Contains(function)) && !Async && !function.IsGenerator) continue;
                if (use.Kind != OpKind.Give) return false;
                var branch = owner.StepsOf(function).FirstOrDefault(step => step.Regions.Any(r => r.Body.Contains(use)));
                if (branch is not { Kind: OpKind.If, Result: { } joined } || !Discarded(joined)) return false;
            }
            return true;
        }

        private bool TestedBeforeUse(Operand.Temp value) =>
            owner.StepsOf(function).Any(op => op.Kind is OpKind.Same or OpKind.Absent or OpKind.Truth or OpKind.TypeOf or OpKind.Missing &&
                op.Operands.Contains(value));

        // spec: TS-ASSIGN-006(4)
        // A predicate can control a branch without anyone using its refinement.
        private bool TestedForNarrowing(Op call, int position)
        {
            // spec: CMP-HIL-004(4). An imported guard may refine a read in a closure.
            if (call.Target is Target.Package) return call.Relies.HasFlag(Relies.PredicateHolds);
            if ((uint)position >= (uint)call.Parts.Count ||
                call.Parts[position].Value is not Operand.Named name) return true;
            // The same immutable binding can be read again at its declared
            // type. Only a narrower use depends on the predicate's answer.
            return owner.StepsOf(function).SkipWhile(step => step != call).Skip(1)
                .Any(step => step.Kind == OpKind.Narrow && step.Operands.Contains(name));
        }

        // A nested default can reach an outer join even when the
        // checker excluded it from both result types.
        private static bool WiderArm(Op choice, Kinds allowed)
        {
            foreach (var region in choice.Regions)
            {
                if (region.Body.LastOrDefault() is not { Kind: OpKind.Give, Operands: [var arm] }) continue;
                if (arm.TypeOf.Only(Kinds.Primitive) && (arm.TypeOf.Kinds & ~allowed) != 0) return true;
                if (arm is Operand.Temp && region.Body.FirstOrDefault(s => s.Result == arm) is { Kind: OpKind.If } inner &&
                    WiderArm(inner, allowed)) return true;
            }
            return false;
        }

        // An inner arm of a chain can give undefined to the next test even
        // if the type only describes a successful lookup.
        private IrType JoinStorage(Op branch)
        {
            // spec: TS-PATTERN-013(9). A guarded spread takes the value
            // that won the branch, even a false guard or a missing object.
            if (owner.Consumers(function, branch.Result!) is
                [{ Kind: OpKind.Object } copy] && copy.Parts.Any(p => p.Kind == PartKind.Spread && p.Value == branch.Result))
                return Any;
            if (owner.partialJoins.TryGetValue(branch, out var literal))
            {
                var layout = owner.Literal(owner.defaultLayouts[literal]);
                KeepLayouts(branch.Result!, layout);
                return IrType.Object;
            }
            var type = TypeOf(branch.Result!.Type);
            // spec: TS-PATTERN-029(6). A known direct call cannot
            // supply the absent arm of an optional chain.
            if (branch.Operands is [Operand.Temp flag] && results.GetValueOrDefault(flag.Id) is IrExpression.Boolean { Value: false } &&
                owner.StepsOf(function).Any(s => s.Result == flag && s.Kind == OpKind.Absent)) return type;
            // spec: TS-COLLECTION-001(32,43). Keep a differently
            // typed default until the destination checks the result.
            const Kinds simple = Kinds.Primitive;
            if (branch.Result.Type.Only(simple) && WiderArm(branch, branch.Result.Type.Kinds | Kinds.Absent))
                return Any;
            // spec: CMP-HIL-005(3,4). A conversion to text observes
            // the selected operand, including an excluded fallback.
            if ((type.Kind == IrTypeKind.Class || branch.Result.Type.Only(simple)) &&
                branch.Regions.Any(r => r.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var arm] } &&
                    (arm.TypeOf.Kinds & ~branch.Result.Type.Kinds & ~Kinds.Absent) != 0) &&
                owner.Consumers(function, branch.Result) is
                    [{ Kind: OpKind.Text } or { Kind: OpKind.Call, Detail: "conversion", Name: "toString" }])
            {
                textChoices.Add(branch.Result);
                return Any;
            }
            if (TableJoin(branch, type) is { } tableSlots) return tableSlots;
            if (ReadJoin(branch, type) is { } readSlots) return readSlots;
            // spec: TS-PATTERN-005(2). The two literal arrays can
            // have different inferred item types. Build both in the
            // slots promised to the caller, before either can escape.
            if ((type.IsArray || type.Kind == IrTypeKind.Object) && branch.Result.Type.Only(Kinds.Array) &&
                branch.Regions.All(r => r.Body is [.., { Kind: OpKind.Array, Result: { } made },
                    { Kind: OpKind.Give, Operands: [var value] }] && value == made))
            {
                IrType? target = owner.Consumers(function, branch.Result) switch
                {
                    [{ Kind: OpKind.Return }] => Returned,
                    [{ Kind: OpKind.Store, Variable: { } local }] => BindingStorage(local),
                    _ => null,
                };
                if (target is { IsArray: true, IsNullable: false } array)
                {
                    foreach (var region in branch.Regions)
                        branchSlots[region.Body[^2].Result!.Id] = array;
                    return array;
                }
            }
            var test = owner.StepsOf(function).FirstOrDefault(s => s.Result == branch.Operands[0]);
            if (type.IsNullable)
            {
                // spec: TS-ASSIGN-016(5). A copy read through its view keeps
                // the keys that the view omits, in a layout of its own.
                if (type.Kind == IrTypeKind.Class)
                    foreach (var region in branch.Regions)
                        if (region.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var given] } && given.TypeOf.Shape != null &&
                            !given.TypeOf.Only(Kinds.Absent) && !AbsentArm(test, region, given) &&
                            TypeOf(given.TypeOf) is { IsShape: true } shown)
                            return shown.OrNull();
                return type;
            }
            // spec: TS-ITERATION-006(22). Flow can exclude an array
            // fallback from the result type. Both arms still need a slot.
            if (owner.TableOf(type) is { IsWeak: false } && branch.Regions.Any(r =>
                r.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var value] } &&
                value.TypeOf.Shape?.Value.Arms.Any(t => t is Caldril.Shapes.Sequence) == true))
                return IrType.Object;
            var optional = type.IsReference ? type.OrNull() : Any;
            foreach (var region in branch.Regions)
            {
                if (region.Body.LastOrDefault() is not { Kind: OpKind.Give, Operands: [var arm] }) continue;
                if (arm is Operand.Constant { Kinds: Kinds.Undefined or Kinds.Null }) return optional;
                // spec: TS-ASSIGN-016(5). A structural arm need not
                // be an instance even if inference picked a class.
                if (type.Kind == IrTypeKind.Class && arm.TypeOf.Shape != null && TypeOf(arm.TypeOf) is { IsShape: true, IsNullable: false } view)
                    return view;
                var source = arm is Operand.Temp item ? owner.StepsOf(function).FirstOrDefault(s => s.Result == item) : null;
                var present = test is { Operands: [var checkedValue] } && checkedValue == arm &&
                    (test.Kind == OpKind.Absent && region.Role == "else" || test.Kind == OpKind.Truth && region.Role == "then");
                // spec: TS-VALUE-001(26). The false arm of && can
                // return an absent left operand even when the right
                // arm alone determined the result type.
                if (AbsentArm(test, region, arm)) return optional;
                if (!present && source?.Detail == "or absent") return optional;
                var from = savedDomains.GetValueOrDefault(arm) ?? source?.From ?? arm.TypeOf;
                // spec: CMP-HIL-005(4), VM-LAYOUT-011(5). A stale
                // missing-only arm may now supply the declared array.
                // A spread only reads it and owns the copied items.
                if (present && arm.TypeOf.Only(Kinds.Absent) && from.Only(Kinds.Array | Kinds.Absent) &&
                    from.May(Kinds.Array) && branch.Result.Type.Only(Kinds.Array) &&
                    owner.Consumers(function, branch.Result) is
                        [{ Kind: OpKind.Array } items] && items.Parts.All(p => p.Value != branch.Result || p.Kind == PartKind.Spread))
                    return IrType.Object;
                // spec: CMP-HIL-005(4). A condition may receive an
                // absent fallback even when the inferred join is present.
                if (!present && from.May(Kinds.Absent) && !branch.Result.Type.May(Kinds.Absent) &&
                    (branch.Result.Type.Only(Kinds.Primitive) && OnlyMissing(from, branch.Result.Type) && PrivateSnapshot(branch.Result) ||
                    owner.Consumers(function, branch.Result) is
                        [{ Kind: OpKind.Truth or OpKind.Absent or OpKind.Missing }])) return optional;
                const Kinds scalar = Kinds.Number | Kinds.String | Kinds.Boolean | Kinds.Absent;
                if (from.Only(scalar) && branch.Result.Type.Only(scalar) && (from.Kinds & ~branch.Result.Type.Kinds) != 0 &&
                    Observed(branch)) return Any;
            }
            return type;
        }

        // `a && b` gives a back only where a is not there, unless a can be a false text, number or boolean.
        private static bool AbsentArm(Op? test, Region region, Operand arm) =>
            test is { Kind: OpKind.Truth, Operands: [var left] } && left == arm && region.Role == "else" &&
            arm.TypeOf.Only(Kinds.Array | Kinds.Object | Kinds.Function | Kinds.Absent);

        // spec: CMP-HIL-005(3,4,9). A private inferred constant is a
        // snapshot, not a demand for the flow type of its initializer.
        // Remember the source domain separately from the local's storage.
        private readonly Dictionary<Operand, TypeRef> savedDomains = [];

        private bool Snapshot(Variable copy) =>
            copy.Kind == VariableKind.Const && copy.IsInferred && copy.Owner == function &&
            !copy.IsCaptured && !IsKept(copy) && !owner.forward.Contains(copy);

        // spec: CMP-HIL-005(1,3,6,9). The same erased body can be
        // called with both a required and an optional result. Keep
        // separate entries only when the body could return a missing item.
        private bool AcceptsMissingResult(Op call, Function called) =>
            called is { Class: null, IsAsync: false, IsGenerator: false, Result.IsOpen: true } &&
            !call.Relies.HasFlag(Relies.OverloadHolds) && call.Result is { } result &&
            (result.Type.Kinds.HasFlag(Kinds.Undefined) || call.Detail == Hil.HilBuilder.OrAbsent ||
             optionalResult && result.Type.IsOpen && owner.Consumers(function, result) is [{ Kind: OpKind.Return }]) &&
            owner.StepsOf(called).Any(static step =>
                step.Kind == OpKind.ReadAt && step.Relies.HasFlag(Relies.InRange) ||
                step is { Target: Target.One, Result.Type.IsOpen: true });

        private bool RequiresItem(Op read)
        {
            if (!read.Relies.HasFlag(Relies.InRange)) return false;
            if (read.Result is not { } item ||
                !item.Type.IsOpen && (read is not { At.Form: "BindingElement", Relies: Relies.InRange, From: null } ||
                    !item.Type.Only(Kinds.Primitive)) ||
                owner.Consumers(function, item) is not
                [{ Kind: OpKind.Store, Variable: { Changes: false } copy }] || !Snapshot(copy)) return true;
            var value = new Operand.Named(copy);
            foreach (var use in owner.Consumers(function, value))
            {
                // spec: CMP-HIL-005(1,3). A pattern can pass a missing
                // item straight to an observer, or to an optional arm of a
                // conditional. A single use requiring the item keeps the trap.
                if (!item.Type.IsOpen)
                {
                    if (use.Kind is OpKind.Same or OpKind.TypeOf or OpKind.Truth or OpKind.Absent or OpKind.Missing ||
                        use is { Target: Target.Library { Name: "Console.log" }, Relies: Relies.FixedGlobal } &&
                            use.Parts.All(p => p.Kind == PartKind.Item)) continue;
                    if (use.Kind == OpKind.Give && owner.StepsOf(function).Any(branch =>
                        branch is { Kind: OpKind.If, Result.Type: { } join } &&
                        join.Only(Kinds.Primitive) && join.May(Kinds.Undefined) && item.Type.Only(join.Kinds) &&
                        branch.Regions.Any(region => region.Body is [.., var last] && last == use))) continue;
                    return true;
                }
                if (use.Kind == OpKind.Return && (optionalResult || function.Result.Kinds.HasFlag(Kinds.Undefined)))
                    continue;
                if (use.Kind is OpKind.Store or OpKind.Return || use.Target is Target.One ||
                    !Observes(use, value, item.Type)) return true;
            }
            return false;
        }

        // spec: CMP-HIL-005(3,9), CMP-HIL-006(12). A join with an
        // omitted required member has no common writable view. Follow
        // inferred copies and use the selected layout for each lookup.
        private readonly Dictionary<Operand, IrType> partialRows = [];

        private void KeepLayouts(Operand row, IrType literal)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            if (!partialRows.TryAdd(row, literal)) return;
            localValues.Add(row);
            foreach (var use in owner.Consumers(function, row))
            {
                if (use.Kind == OpKind.Store && use.Variable is { } copy && Snapshot(copy))
                    KeepLayouts(new Operand.Named(copy), literal);
                else if (use.Kind is not (OpKind.Read or OpKind.Same or OpKind.Has or OpKind.Truth or OpKind.Absent))
                    throw new NotYetException("a required view of an object with a missing member");
            }
        }

        private bool PrivateSnapshot(Operand.Temp value) =>
            !value.Type.May(Kinds.Absent) && value.Type.Shape != null &&
            owner.Consumers(function, value) is
                [{ Kind: OpKind.Store, Variable: { } copy }] && Snapshot(copy);

        private bool SaveOptional(Operand.Temp value)
        {
            var type = value.Type;
            if (!PrivateSnapshot(value)) return false;
            savedDomains[value] = new(type.Text + " | null | undefined", type.Kinds | Kinds.Absent)
            {
                Shape = new(() => Caldril.Shapes.Ty.Or(type.Shape!.Value, Caldril.Shapes.Ty.Null, Caldril.Shapes.Ty.Undefined)),
            };
            return true;
        }

        private bool Observes(Op use, Operand value, TypeRef from) => use.Kind switch
        {
            OpKind.Call when use.Relies.HasFlag(Relies.OverloadHolds) => false,
            OpKind.Same or OpKind.TypeOf or OpKind.Absent or OpKind.Missing or OpKind.Truth => true,
            OpKind.Text => from.Only(Kinds.Primitive),
            OpKind.Binary when use.Name == "+" && from.Only(Kinds.Primitive) =>
                use.Operands.Any(other => other != value && other.TypeOf.Only(Kinds.String)),
            OpKind.Store when use.Variable is { } destination =>
                Snapshot(destination) || destination.Type.IsOpen || destination.Type == from,
            _ when use.Target is Target.Library { Name: "String" or "Console.log" or "Console.error" or
                "Console.warn" or "Console.info" or "Console.debug" } => !from.May(Kinds.Held) || !value.TypeOf.Only(Kinds.Absent),
            _ => AcceptsOriginal(use, value, from),
        };

        private IrExpression SnapshotValue(Operand.Named name, TypeRef from)
        {
            var raw = Read(name.Variable);
            if (owner.current.Op is { } use && (Observes(use, name, from) ||
                use.Kind == OpKind.Give && (OnlyMissing(from, name.TypeOf) ||
                    name.TypeOf.Only(Kinds.Absent) && from.Only(Kinds.Primitive) && given.Peek()?.Type == Any)))
            {
                owner.recording?.Skip(use, $"This use of {name.Variable.Name} works for every type the value can have.");
                return raw;
            }
            Check(raw, name.TypeOf, Relies.Unchanged);
            return Fit(raw, TypeOf(name.TypeOf));
        }

        private static bool OnlyMissing(TypeRef from, TypeRef narrowed) =>
            from.Shape?.Value is { } original && narrowed.Shape?.Value is { } wanted &&
            original.Arms.Where(a => a != Caldril.Shapes.Ty.Null && a != Caldril.Shapes.Ty.Undefined)
                .All(a => wanted.Arms.Contains(a));

        // spec: CMP-HIL-005(3,4). Optional chaining tests the saved
        // receiver. A use in the present arm requires only the original
        // non-null type. Keep an earlier check for a required result.
        private bool GuardedReceiver(Op read, Op use)
        {
            var value = read.Result!;
            if (read.CheckLiteral || read.From is not { } from || !from.May(Kinds.Absent) ||
                !OnlyMissing(from, value.Type) && !(value.Type.Only(Kinds.Absent) && from.Only(Kinds.Array | Kinds.Absent)) ||
                use.Kind is not (OpKind.Read or OpKind.ReadAt or OpKind.Call) ||
                !(use.Operands is [var receiver, ..] && receiver == value || use.Target is Target.Value { Held: var callee } && callee == value) ||
                use.Parts.Any(p => p.Value == value || p.Key == value)) return false;
            foreach (var branch in owner.StepsOf(function))
            {
                if (branch is not { Kind: OpKind.If, Result: { } result, Operands: [var condition] } ||
                    !branch.Regions.Any(r => r.Role == "else" && r.Body.Contains(use)) ||
                    !owner.StepsOf(function).Any(s => s.Result == condition && s.Kind == OpKind.Absent &&
                        s.Operands is [var tested] && tested == value)) continue;
                if (Observed(branch) || owner.Consumers(function, result) is
                    [{ Kind: OpKind.Store, Variable.Type.Shape: { } place }] &&
                    place.Value.Arms.Contains(Caldril.Shapes.Ty.Undefined)) return true;
            }
            return false;
        }

        private bool Observed(Op read)
        {
            var value = read.Result!;
            var tested = false;
            var givenToBranch = false;
            foreach (var use in owner.Consumers(function, value))
            {
                switch (use.Kind)
                {
                    case OpKind.Absent or OpKind.Truth or OpKind.Missing:
                        tested = true;
                        break;
                    // spec: TS-ASSIGN-006(4). A callback may have changed
                    // a captured local. A return at its declared type
                    // needs the current value, not the earlier refinement.
                    case OpKind.Return when read.Kind == OpKind.Load && read.From?.Shape?.Value is { } source &&
                        !function.IsAsync && !function.IsGenerator && function.Result.Shape?.Value is { } result &&
                        source.Arms.All(a => result.Arms.Contains(a)):
                    case OpKind.Store when use.Variable is { } destination && read.From is { } declared &&
                        (destination.Type.IsOpen || destination.Type == declared ||
                         // spec: CMP-HIL-005(3). A type alias can spell
                         // the same primitive domain differently.
                         declared.Only(Kinds.Primitive) && declared.Shape?.Value is { } actual &&
                         destination.Type.Shape?.Value is { } accepted && actual.Arms.All(a => accepted.Arms.Contains(a)) ||
                         !read.CheckLiteral &&
                         read.Relies.HasFlag(Relies.Unchanged) && Snapshot(destination) &&
                         (OnlyMissing(declared, value.Type) || value.Type.Only(Kinds.Absent))):
                    case OpKind.Text when LocalRead(read) || read.From?.Only(Kinds.Primitive) == true:
                    case OpKind.Same or OpKind.TypeOf:
                        break;
                    // A proved narrowing already has the cheaper representation.
                    case OpKind.Binary when !read.Relies.HasFlag(Relies.Unchanged): return false;
                    case OpKind.Store: return false;
                    // spec: CMP-HIL-005(9). A private snapshot of
                    // a conditional observes either arm before use.
                    case OpKind.Give when !read.CheckLiteral && read.From is { } before &&
                        OnlyMissing(before, value.Type) && value.Type.Only(Kinds.Primitive) &&
                        owner.StepsOf(function).Any(b => b.Kind == OpKind.If && b.Result is { } join &&
                            join.Type == value.Type && b.Regions.Any(r => r.Body.Contains(use)) && PrivateSnapshot(join)):
                        break;
                    case OpKind.Give:
                        givenToBranch = true;
                        break;
                    default:
                        if (read.Relies.HasFlag(Relies.Unchanged) && GuardedReceiver(read, use)) break;
                        if (use.Target is Target.Library { Name: "String" or "Console.log" or "Console.error" or "Console.warn" or "Console.info" or "Console.debug" })
                        {
                            if (read.From?.May(Kinds.Held) == true && value.Type.Only(Kinds.Absent)) return false;
                            break;
                        }
                        if (read.From is not { } from || !Observes(use, value, from)) return false;
                        break;
                }
            }
            // spec: CMP-HIL-005(3). The test for a pattern default
            // establishes presence only. Its other arm still uses the literal.
            return !givenToBranch || tested && !read.CheckLiteral;
        }

        private bool AcceptsOriginal(Op use, Operand value, TypeRef from)
        {
            if (use.Operands.Contains(value) || use.Held == value || use.Target is Target.Value { Held: var callee } && callee == value ||
                !use.Parts.Any(p => p.Value == value)) return false;
            for (int i = 0; i < use.Parts.Count; i++)
            {
                var part = use.Parts[i];
                if (part.Key == value || part.Kind == PartKind.Spread) return false;
                if (part.Value != value) continue;
                if (KeepsOriginal(use, value, from)) return true;
                // spec: TS-COLLECTION-001(47). An indirect call also
                // checks its argument at the declared parameter type.
                // So does a method that is called through its receiver.
                if ((use.Target is Target.Value target ? target.Held : use.Target is Target.Through ? use.Held : null) is { } called &&
                    from.Only(Kinds.Primitive) && called.TypeOf.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable callable] &&
                    i < callable.Parameters.Length && from.Shape?.Value is { } union &&
                    (callable.Parameters[i] == Caldril.Shapes.Ty.Unknown || union.Arms.All(a => callable.Parameters[i].Arms.Contains(a)))) continue;
                if (use.Target is Target.One { Function: var direct } && Takes(direct, i)) continue;
                // spec: CMP-HIL-005(3,4). A method and every override of it
                // take the value the variable holds now.
                if (use.Target is Target.OneOf { And: null, Functions: { Count: > 0 } methods } && from.Only(Kinds.Primitive) &&
                    methods.All(method => Takes(method, i))) continue;
                // JSON.stringify writes whatever is there.
                if (i == 0 && use.Target is Target.Library { Name: "JSON.stringify" } && from.Only(Kinds.Primitive)) continue;
                if (owner.changedItems.ContainsKey(use)) continue;
                if (use.Kind == OpKind.Object && (owner.defaultLayouts.GetValueOrDefault(use) ??
                        (use.Result?.Type.Shape?.Value.Arms.ToArray() is [var whole] ? whole : null)) is Caldril.Shapes.View view &&
                    view.Ordered.Any(m => m.Key.Name == part.Name && from.Shape is { } shape &&
                        shape.Value.Arms.All(a => m.Type.Arms.Contains(a)))) continue;
                return false;
            }
            return true;

            bool Takes(Function called, int at) => at < called.Parameters.Count &&
                (called.Parameters[at].Type == from || called.Parameters[at].Type.IsOpen && !GivesBack() ||
                 from.Only(Kinds.Primitive) && from.Shape?.Value is { } original &&
                 called.Parameters[at].Type.Shape?.Value is { } accepted && original.Arms.All(a => accepted.Arms.Contains(a)));

            // The call gives the value back at the narrower type that TypeScript inferred from it.
            bool GivesBack() => from.Only(Kinds.Primitive) && !OnlyMissing(from, value.TypeOf) &&
                (use.Detail == Hil.HilBuilder.Narrowed ||
                 use.Detail == Hil.HilBuilder.NarrowedResult && use.Result is { } result && !TakenLoosely(result, from));
        }
    }
}
