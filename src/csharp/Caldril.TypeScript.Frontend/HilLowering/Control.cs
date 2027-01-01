using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private IrLocal? caught;
        private Dictionary<Variable, IrLocal>? caughtBindings;

        // spec: VM-TRAP-003(1), CMP-IR-027(4). Only the guest error code
        // enters a TypeScript catch. Every soft throw and cancellation must
        // unwind the language's explicit and implicit finalizers.
        private static IrStatement.Try Protected(ImmutableArray<IrStatement> work, IrCatch? handler, ImmutableArray<IrStatement>? cleanup) =>
            new(work, handler, cleanup) { FinallyKind = cleanup == null ? IrFinallyKind.CatchOwnCode : IrFinallyKind.Handler };

        private void Try(Op op)
        {
            owner.ErrorClass("Error");
            var outer = caught;
            var first = Apart(op.Regions[0].Body);
            IrCatch? handler = null;
            if (op.Regions.FirstOrDefault(r => r.Role == "catch") is { } rescue)
            {
                caught = Local("caught", IrType.Of(owner.ErrorClass("Error")));
                // Only a direct, unchanged catch binding still denotes this
                // handler's error. A resumable catch can outlive the handler.
                var direct = resumeInput == null && rescue.Body is
                    [{ Kind: OpKind.Global, Name: "what was thrown", Result: { } value },
                     { Kind: OpKind.Declare, Variable: { Changes: false } binding },
                     { Kind: OpKind.Store, Variable: var target, Operands: [var source] }, ..] &&
                    target == binding && source == value ? binding : null;
                if (direct != null) (caughtBindings ??= []).Add(direct, caught);
                handler = new(null, caught, Apart(rescue.Body));
                if (direct != null) caughtBindings!.Remove(direct);
                caught = outer;
            }
            var last = op.Regions.FirstOrDefault(r => r.Role == "finally");
            if (resumeInput is null && last is not null && Program.Walk(last.Body).Any(s => s.Kind is OpKind.Return or OpKind.Break or OpKind.Continue))
                throw new NotYetException("a jump from finally");
            body.Add(Protected(first, handler, last is null ? null : Apart(last.Body)));
        }

        // spec: TS-PATTERN-017(6). An array pattern describes the
        // destinations. It can consume a generator as well as an array.
        private IrType LoopItem(Op op, IrType source)
        {
            if (Program.Walk(op.Regions[0].Body).Any(use => use is { Kind: OpKind.Items, Item: not null } &&
                use.Operands[0] == op.Item)) return source;
            // Keep a loop variable in the same
            // template slot as its array element. Its constraint may
            // be only a read view of that element.
            if (source.IsTypeParameter &&
                Program.Walk(op.Regions[0].Body).Any(use =>
                use is { Kind: OpKind.Store, Variable: { } local, Operands: [var input] } &&
                input == op.Item && BindingStorage(local) == source)) return source;
            // spec: TS-PATTERN-002(18). A binding pattern need not have
            // the same literal layout as the object it reads.
            var item = TypeOf(op.Item!.Type);
            if (KeepTable(op, source, item)) return source.NonNull();
            return source.IsShape && item.Kind == IrTypeKind.Class && owner.classes[item.Index].IsLiteral ? source : item;
        }

        private void ForEach(Op op)
        {
            if (op.Name == "in") { ForIn(op); return; }
            if (op.Name is not ("of" or "await of")) throw new NotYetException("for " + op.Name);
            if (op.Operands[0] is Operand.Temp key && indexedLoops.TryGetValue(key.Id, out var indexed))
            {
                WalkIndexed(op, Get(indexed.Source), indexed.Mode);
                return;
            }
            if (op.Operands[0] is Operand.Temp cursor && tableLoops.TryGetValue(cursor.Id, out var loopSource))
            {
                WalkTable(op, Get(loopSource.Source), loopSource.Table, loopSource.Mode);
                return;
            }
            var source = IterationSource(op.Operands[0], Value(op.Operands[0]));
            if (owner.IsRegex(source.Type, true)) source = Texts(source);
            if (source.Type == owner.asyncIterator && op.Name != "await of") throw new NotYetException("synchronous use of an async generator");
            if (source.Type == owner.iterator || source.Type == owner.asyncIterator) { Iterate(op, source); return; }
            if (owner.TableOf(source.Type) is { } table)
            {
                WalkTable(op, source, table, table.IsMap ? "entries" : "values");
                return;
            }
            if (owner.IsProviders(source.Type))
                WalkIndexed(op, source, "providers");
            else if (owner.ByteKind(source.Type) is { } bytes && bytes.IsTypedArray())
                WalkIndexed(op, source, "values", bytes);
            else if (source.Type.IsArray || source.Type == IrType.String) WalkIndexed(op, source, "values");
            else Iterate(op, source);
        }

        // The request that reports done takes a turn too.
        private void FinishLoop(IrStatement loop, int leave, bool waits)
        {
            if (waits)
            {
                var done = Local("finished", IrType.Boolean);
                body.Add(Set(done, False));
                body.Add(Protected(
                    [new IrStatement.Labelled(leave, [loop, Set(done, True), Do(SyncValue(True))])], null,
                    [IrCode.If(Not(Get(done)), Do(Await(True)))]));
            }
            else body.Add(new IrStatement.Labelled(leave, [loop]));
        }

        // The keys are listed before the first turn, and one that is deleted since is left out.
        private void ForIn(Op op)
        {
            var source = Local("object", Value(op.Operands[0]).Type);
            body.Add(Set(source, Value(op.Operands[0])));
            var table = owner.TableOf(source.Type);
            var keys = Local("keys", IrType.ArrayOf(IrType.String));
            body.Add(Set(keys, Enumerate("Object.keys", Get(source), keys.Type)));
            var (leave, next) = (nextLabel++, nextLabel++);
            labels[op.Detail!] = (leave, next);
            var i = Local("index", IrType.Number);
            var held = Local("item", TypeOf(op.Item!.Type));
            results[op.Item.Id] = Get(held);
            body.Add(Set(i, Num(0)));
            var key = At(Get(keys), Get(i));
            var turn = new IrStatement.Labelled(next, Apart(op.Regions[0].Body));
            body.Add(new IrStatement.Labelled(leave, [new IrStatement.Loop(Lt(Get(i), Length(Get(keys))),
                [table is null ? new IrStatement.If(True, [Set(held, Fit(key, held.Type)), turn], [])
                    : new IrStatement.If(owner.library.CollectionHas(table, Get(source), key), [Set(held, Fit(key, held.Type)), turn], [])],
                [Set(i, Add(Get(i), Num(1)))])]));
        }

        // Find the first match before running any clause. A default in the middle can fall through too.
        private void Switch(Op op)
        {
            var leave = nextLabel++;
            labels[op.Name!] = (leave, -1);
            var key = Local("switch", Any);
            var index = Local("clause", IrType.Number);
            body.Add(Set(key, Fit(Value(op.Operands[0]), Any)));
            body.Add(Set(index, Num(-1)));
            var otherwise = op.Regions.Count;
            List<Region> clauses = [];
            ImmutableArray<IrStatement> work = [];
            var tested = Local("test", Any);
            foreach (var region in op.Regions)
            {
                if (region.Role == "test")
                {
                    given.Push(tested);
                    work = Apart(region.Body);
                    given.Pop();
                    continue;
                }
                if (region.Role == "default") otherwise = clauses.Count;
                else
                {
                    var test = region.Test is { } t ? Value(t) : Get(tested);
                    body.Add(new IrStatement.If(Lt(Get(index), Num(0)),
                        [.. work, IrCode.If(SameIdentity(Get(key), test), Set(index, Num(clauses.Count)))], []));
                    work = [];
                }
                clauses.Add(region);
            }
            body.Add(IrCode.If(Lt(Get(index), Num(0)), Set(index, Num(otherwise))));
            body.Add(new IrStatement.Labelled(leave, [.. clauses.Select((c, i) =>
                new IrStatement.If(Le(Get(index), Num(i)), Apart(c.Body), []))]));
        }
    }
}
