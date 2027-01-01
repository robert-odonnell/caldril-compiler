using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-COLLECTION-001(73)
        // A fresh container can keep a wider value until it is read. Only use
        // this layout when no writer or other function can see the container.
        private readonly HashSet<Operand> localValues = [];
        private readonly HashSet<int> localLayouts = [];
        private readonly HashSet<(int Layout, int Field)> scalarFields = [];
        private readonly HashSet<Operand> wider = [];

        private bool StaysHere(Op literal)
        {
            if (literal.Result is not { } made || literal.Kind is not (OpKind.Array or OpKind.Object) ||
                literal.Parts.Any(p => p.Kind is not (PartKind.Item or PartKind.Member))) return false;
            foreach (var use in owner.Consumers(function, made))
            {
                if (use.Kind is OpKind.Object or OpKind.Array && StaysHere(use)) continue;
                // spec: CMP-HIL-005(9). A destructuring pattern may
                // consume the fresh literal immediately, with no binding
                // for the container and only private snapshots of items.
                if (use.Kind == OpKind.Read && use.Result is { } field && PrivateSnapshot(field)) continue;
                if (use.Kind == OpKind.Items && use.Item is { } items &&
                    owner.Consumers(function, items).All(s =>
                        s.Kind == OpKind.ReadAt && s.Result is { } part && PrivateSnapshot(part))) continue;
                if (use.Kind != OpKind.Store || use.Variable is not { Kind: VariableKind.Const, IsCaptured: false } variable ||
                    IsKept(variable) || owner.forward.Contains(variable)) return false;
                var name = new Operand.Named(variable);
                foreach (var step in owner.Consumers(function, name))
                    if (step.Kind is not (OpKind.Read or OpKind.ReadAt) && step.Target is not Target.Library { Name: "Console.log" })
                        return false;
            }
            return true;
        }

        private bool KeepsOriginal(Op literal, Operand value, TypeRef from)
        {
            const Kinds plain = Kinds.String | Kinds.Boolean | Kinds.Number | Kinds.Absent;
            return from.Only(plain) && from.May(Kinds.Absent) && StaysHere(literal) &&
                // Storage finds a missing string or number where it is read. Nothing would find a number
                // read as null, or another text read as "a", so there every reader has to take the original.
                (OnlyMissing(from, value.TypeOf) || literal.Parts.Where(p => p.Value == value).All(p => ReadLoosely(literal.Result!, [p.Name], from)));
        }

        // Follows the containers a value was put in, from the innermost outwards, to the reads that take it out again.
        // spec: CMP-HIL-005(3,4)
        private bool ReadLoosely(Operand container, ImmutableStack<string?> path, TypeRef from)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            foreach (var use in owner.Consumers(function, container))
            {
                if (use.Kind is OpKind.Object or OpKind.Array)
                {
                    if (!use.Parts.Where(p => p.Value == container).All(p => ReadLoosely(use.Result!, path.Push(p.Name), from))) return false;
                }
                else if (use.Kind == OpKind.Store && use.Variable is { } binding)
                {
                    if (!ReadLoosely(new Operand.Named(binding), path, from)) return false;
                }
                else if (use.Kind is OpKind.Read or OpKind.ReadAt && use.Result is { } item)
                {
                    if (use.Kind == OpKind.Read && path.Peek() is { } name && use.Name != name) continue;
                    if (!(path.Pop() is { IsEmpty: false } rest ? ReadLoosely(item, rest, from) : TakenLoosely(item, from))) return false;
                }
            }
            return true;
        }

        // Every use only shows, compares or copies the value, or takes it at its declared type.
        private bool TakenLoosely(Operand value, TypeRef from) => owner.Consumers(function, value).All(use =>
            use.Kind == OpKind.Store && use.Variable is { } copy && Snapshot(copy) ? TakenLoosely(new Operand.Named(copy), from) :
            // `o.n ?? 0` gives the value to the result of the choice.
            use.Kind == OpKind.Give ? owner.StepsOf(function).FirstOrDefault(b => b.Regions.Any(r => r.Body.Contains(use))) is { Kind: OpKind.If, Result: { } joined } &&
                TakenLoosely(joined, from) : Observes(use, value, from));

        private bool LocalRead(Op op) => op.Kind is OpKind.Read or OpKind.ReadAt && localValues.Contains(op.Operands[0]);

        private IrType ItemStorage(IrType wanted, Operand source)
        {
            if (!wider.Contains(source) && !localValues.Contains(source)) return wanted;
            var value = Inspect(source);
            if (localValues.Contains(source)) return value.Type;
            if (wanted == IrType.String && value.Type == wanted.OrNull()) return value.Type;
            if (wanted.Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String && value.Type == Any) return Any;
            return wanted;
        }

        private IrType LiteralStorage(Op op, IrType type)
        {
            if (!op.Parts.Any(p => wider.Contains(p.Value) || localValues.Contains(p.Value)) || !StaysHere(op)) return type;
            var fields = owner.classes[type.Index].Fields.ToArray();
            if (fields.Any(field => field.AssignedFlag is not null)) return type;
            bool changed = false;
            foreach (var part in op.Parts)
            {
                var index = Array.FindIndex(fields, field => field.Name == part.Name);
                if (index < 0) continue;
                var item = ItemStorage(fields[index].Type, part.Value);
                if (fields[index].Type == item) continue;
                if (item == Any) scalarFields.Add((owner.classes.Count, index));
                fields[index] = fields[index] with { Type = item };
                changed = true;
            }
            if (!changed) return type;
            var id = owner.classes.Count;
            owner.classes.Add(new IrClass($"<>local{id}", null, [.. fields], []) { IsLiteral = true });
            localLayouts.Add(id);
            localValues.Add(op.Result!);
            return IrType.Of(id);
        }

        private IrType ArrayStorage(Op op, IrType type)
        {
            if (!type.IsArray || type.ElementType() != IrType.String ||
                !op.Parts.Any(p => wider.Contains(p.Value) && Value(p.Value).Type == IrType.String.OrNull()) || !StaysHere(op)) return type;
            localValues.Add(op.Result!);
            return IrType.ArrayOf(IrType.String.OrNull());
        }

        // spec: TS-PATTERN-008(2). A local called directly can keep
        // its original signature. Apply then packs rest arguments once.
        private bool DirectCalls(Variable binding)
        {
            if (binding.Kind is not (VariableKind.Const or VariableKind.Let) || binding.IsCaptured || IsKept(binding) ||
                binding.Kind == VariableKind.Let && owner.StepsOf(function).Count(s => s.Kind == OpKind.Store && s.Variable == binding) != 1 ||
                owner.forward.Contains(binding) || binding.Owner != function) return false;
            if (!Called(new Operand.Named(binding))) return false;
            return owner.StepsOf(function).Where(op => op.Kind == OpKind.Load && op.Variable == binding)
                .All(op => op.Result is { } result && Called(result));

            bool Called(Operand name) => owner.Consumers(function, name).All(op =>
                // spec: TS-FUNCTION-009(26). Equality needs identity alone.
                op.Kind == OpKind.Same ||
                // spec: TS-PATTERN-026(4). Array callbacks pack the
                // supplied arguments with the actual function's signature.
                op is { Target: Target.Library { Name: "Array.forEach" or "ReadonlyArray.forEach" }, Parts: [{ Value: var arg }] } && arg == name ||
                op is { Kind: OpKind.Call, Target: Target.Value target } && target.Held == name &&
                op.Parts.All(p => p.Value != name) && !op.Operands.Contains(name));
        }

        // spec: TS-LIBRARY-005(2). Keep the real signatures of a local
        // record whose only use is calling its properties. The read of
        // the function still precedes evaluation of the arguments.
        private bool LocalMethods(Variable binding, IrType type)
        {
            if (type.Kind != IrTypeKind.Class || !owner.classes[type.Index].IsLiteral ||
                !owner.classes[type.Index].Fields.Any(f => f.Type.Kind == IrTypeKind.Function && owner.rest.Contains(f.Type.Index)))
                return false;
            var receiver = new Operand.Named(binding);
            return owner.Consumers(function, receiver).All(s =>
                s.Kind == OpKind.Read && s.Result is { } field && methods.Contains(field.Id) ||
                s is { Target: Target.Through, Operands: [var source] } && source == receiver &&
                    s.Parts.All(p => p.Value != receiver));
        }

        // spec: TS-PATTERN-001(7), CMP-HIL-009(4). Choose the
        // field slots of the sole destination before the literal
        // escapes. A read-only nested record can require a witness.
        private IrType? NestedSlots(Op op, IrType type)
        {
            if (!type.IsArray && !(type.Kind == IrTypeKind.Class && owner.classes[type.Index].IsLiteral) ||
                op.Parts.Any(p => p.Kind is not (PartKind.Member or PartKind.Item))) return null;
            var uses = owner.Consumers(function, op.Result!);
            if (uses is not [var use]) return null;
            IrType target;
            if (use is { Kind: OpKind.Store, Variable: { } binding })
            {
                // spec: CMP-HIL-009(2), VM-LAYOUT-011(5). A private
                // literal has no array alias yet. Allocate the binding's
                // exact slots and convert each record as it goes in.
                if (type.IsArray) return null;
                target = BindingStorage(binding);
            }
            else if (use is { Kind: OpKind.Object } && use.Parts.FirstOrDefault(p => p.Value == op.Result).Name is { } key &&
                TypeOf(use.Result!.Type) is { Kind: IrTypeKind.Class } row && NestedSlots(use, row) is { } outer &&
                owner.classes[outer.Index].Fields.FirstOrDefault(f => f.Name == key) is { } slot)
                target = slot.Type;
            else return null;
            if (type == target || target.IsNullable) return null;
            if (type.IsArray)
                return target.IsArray && (target.ElementType().IsShape || target.ElementType().Kind == IrTypeKind.Object)
                    ? target : null;
            if (target.Kind != IrTypeKind.Class || !owner.classes[target.Index].IsLiteral) return null;
            var from = owner.classes[type.Index].Fields;
            var to = owner.classes[target.Index].Fields;
            return from.Length == to.Length && from.Zip(to).All(pair =>
                pair.First.Name == pair.Second.Name && pair.First.AssignedFlag == pair.Second.AssignedFlag &&
                (pair.First.Type == pair.Second.Type || pair.Second.Type.IsShape ||
                    pair.First.Type.IsArray && pair.Second.Type.IsArray)) ? target : null;
        }

        private void StoreBinding(Variable binding, Operand value)
        {
            if (savedDomains.TryGetValue(value, out var from) && Snapshot(binding))
            {
                var raw = Inspect(value);
                variables[binding] = Local(binding.Name, raw.Type);
                savedDomains[new Operand.Named(binding)] = from;
                Write(binding, raw);
            }
            else if (localValues.Contains(value) && binding.Kind is VariableKind.Const or VariableKind.Parameter &&
                !binding.IsCaptured && !IsKept(binding))
            {
                var item = Value(value);
                variables[binding] = Local(binding.Name, item.Type);
                localValues.Add(new Operand.Named(binding));
                if (entryViews.Contains(value)) entryViews.Add(new Operand.Named(binding));
                Write(binding, item);
            }
            else
            {
                var incoming = wider.Contains(value) ? Inspect(value) : Value(value);
                var declared = BindingStorage(binding);
                if (declared.IsShape && StoreEnumView(binding, value, incoming)) return;
                // spec: TS-FUNCTION-012(25). An overloaded name keeps
                // the implementation signature as well as its identity.
                if (binding.Kind == VariableKind.Const && !binding.IsCaptured && !IsKept(binding) &&
                    !owner.forward.Contains(binding) && binding.Owner == function &&
                    (declared.IsShape && LocalMethods(binding, incoming.Type) ||
                     declared.Kind == IrTypeKind.Object && value is Operand.Code && incoming.Type.Kind == IrTypeKind.Function))
                {
                    variables[binding] = Local(binding.Name, incoming.Type);
                    localValues.Add(new Operand.Named(binding));
                    Write(binding, incoming);
                    return;
                }
                // spec: TS-FUNCTION-009(20). An enumeration function
                // returns fresh arrays. Check the items at their use.
                if (incoming.Type is { Kind: IrTypeKind.Function, IsNullable: false } &&
                    declared.Kind == IrTypeKind.Function &&
                    (owner.rest.Contains(incoming.Type.Index) ||
                        // spec: CMP-HIL-010(4). Direct calls can use the original fixed
                        // parameters when they accept a rest item or undefined.
                        owner.rest.Contains(declared.Index) && owner.signatures[declared.Index].Parameters is [{ IsArray: true } pack] &&
                            owner.signatures[incoming.Type.Index].Parameters.All(t =>
                                t == Any || t.IsNullable && t.NonNull() == pack.ElementType()) ||
                        incoming is IrExpression.GetField field &&
                        field.Target == State && owner.signatures[incoming.Type.Index].Result.IsArray &&
                        owner.signatures[declared.Index].Result.IsArray && owner.globalConversions.ContainsValue(field.Field)) &&
                    incoming.Type != declared && DirectCalls(binding))
                {
                    variables[binding] = Local(binding.Name, incoming.Type);
                    Write(binding, incoming);
                    return;
                }
                // spec: TS-FUNCTION-009(13). A later default sees this
                // parameter with its initializer already applied.
                if (binding.Kind == VariableKind.Parameter && binding.Owner == function && !Shared(binding) &&
                    variables[binding].Type != declared && Defaults(binding))
                    variables[binding] = Local(binding.Name, declared);
                Write(binding, Fit(incoming, declared, declared.IsArray && declared != incoming.Type && ReadsOnly(binding)));
            }
        }
    }
}
