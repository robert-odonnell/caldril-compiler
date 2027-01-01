using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly List<IrStatement> childStart = [];
    private string? entryFile;
    private readonly HashSet<Function> childModules = [];
    private HashSet<Function>? isolateRuns;
    // A method can be called directly and through a detached method value.
    // Both entries contain the same source isolate and copy the same bindings.
    private readonly Dictionary<Function, List<int>> isolateEnvironments = [];
    private bool RunsInChild(Function f) => (isolateRuns ??= [.. AllOps
        .Where(pair => pair.Op is { Kind: OpKind.Isolate, Target: Target.One })
        .Select(pair => ((Target.One)pair.Op.Target!).Function)]).Contains(f);

    private sealed partial class FunctionLowering
    {
        private bool isolated;

        // spec: TS-ISOLATE-003(1), TS-ISOLATE-004(3)
        // A library starts afresh in the child. Only locals and the
        // entry file's bindings have to travel with the closure.
        private bool ChildBinding(Variable variable)
        {
            if (variable.Owner.Kind != FunctionKind.Module || variable.Owner.File == owner.entryFile) return false;
            if (IsKept(variable) && owner.childModules.Contains(variable.Owner)) return true;
            throw new NotYetException($"Caldril cannot initialize '{variable.Name}' in the child. Move it to a library file without initialization effects.");
        }

        // spec: TS-ISOLATE-003(1), TS-ISOLATE-004(3)
        private void CopyRun(Function run)
        {
            if (owner.links[run] is [var linked, ..])
                throw new NotYetException($"Caldril cannot yet compile this isolate because it captures '{(linked.Called is { Length: > 0 } name ? name : linked.Name)}', which is declared inside another function. Move the helper to the top level.");
            if (run.Within != function || run.IsDeclared || run.IsGenerator || owner.linked.Contains(run) ||
                run.Parameters.Count != 0)
                throw new NotYetException("an indirect isolate function");
            List<Variable> bindings = [];
            foreach (var step in owner.StepsOf(run))
            {
                if (step.Kind == OpKind.Store && step.Variable is { } target && target.Owner != run)
                    throw new NotYetException($"Caldril cannot yet compile this isolate because it assigns the captured '{target.Written}'. Write to a local variable instead.");
                if (step.Kind == OpKind.Class || step.Function is { } nested && !owner.RunsInChild(nested) &&
                    (owner.captures[nested].Any(v => v.Owner != run) || owner.StepsOf(nested).Any(op =>
                        op.Variable?.Owner.Kind == FunctionKind.Module ||
                        op.Uses.OfType<Operand.Named>().Any(v => v.Variable.Owner.Kind == FunctionKind.Module))))
                    throw new NotYetException("a nested closure in an isolate function");
                foreach (var v in step.Uses.OfType<Operand.Named>().Select(n => n.Variable).Append(step.Variable))
                    if (v != null && v.Owner != run && !ChildBinding(v) && !bindings.Contains(v)) bindings.Add(v);
            }
            // spec: TS-LIBRARY-006(8). Resolve an immutable alias
            // of the console in the child, under its own grants.
            bindings.RemoveAll(ChildConsole);
            var values = bindings.Select(Read).ToArray();
            for (int i = 0; i < values.Length; i++)
            {
                var type = values[i].Type;
                if (type == IrType.Number || type == IrType.Boolean || type == IrType.String) continue;
                var binding = bindings[i];
                throw new NotYetException($"Caldril cannot yet compile this isolate because it captures '{binding.Written}', of type '{binding.Type.Text}'. Pass a string, number or boolean.");
            }
            var signature = owner.FunctionType(run);
            if (!owner.isolateEnvironments.TryGetValue(run, out var layouts))
                owner.isolateEnvironments.Add(run, layouts = []);
            var env = layouts.FindIndex(id => owner.classes[id].Fields.Select(field => field.Type)
                .SequenceEqual(values.Select(value => value.Type)));
            if (env >= 0) env = layouts[env];
            else
            {
                var index = owner.Reserve();
                env = owner.classes.Count;
                owner.classes.Add(new("<>isolated" + index, null, [.. values.Select((x, i) => new IrField("capture" + i, x.Type))],
                    [], ClosureBody: index));
                layouts.Add(env);
                var code = new FunctionLowering(owner, run) { isolated = true, environment = new(env, signature, bindings) };
                code.CheckChild(run);
                var lowered = code.Lower();
                owner.functions[index] = layouts.Count == 1 ? lowered : lowered with { Name = $"<>isolated{index}.{lowered.Name}" };
            }
            var saved = made[run] = Local("run", signature);
            body.Add(Set(saved, new IrExpression.Closure(env, [.. values], signature.Index)));
        }

        private bool ChildConsole(Variable variable) =>
            owner.libraryAliases.GetValueOrDefault(variable) is "console" or "console.log" or "console.warn" or
                "console.info" or "console.error" or "console.debug";

        private IrExpression IsolatedValue(Variable variable)
        {
            if (ChildConsole(variable)) return Global(owner.libraryAliases[variable]);
            var at = environment!.Captures.IndexOf(variable);
            if (at < 0) throw new NotYetException("an unbound isolate capture");
            return new IrExpression.GetField(Get(self!), at, owner.classes[environment.Index].Fields[at].Type);
        }

        // spec: TS-ISOLATE-005(1), VM-CAP-003(1)
        // The options have a single use. Keep the fields in the types in
        // which they were written, before an optional property erases them.
        private readonly Dictionary<int, Dictionary<string, IrExpression>> isolateOptions = [];

        private HashSet<int>? optionIds;

        // spec: TS-ISOLATE-005(1). A method supplied as the answer
        // runs on its original receiver in the parent isolate.
        private IrExpression? RequestReceiver(Op op)
        {
            if (op is not { Kind: OpKind.Read, Detail: "method", Result: { } method, Operands: [var source] } ||
                source is Operand.Outside || Resolve(source) is Operand.Made ||
                !owner.StepsOf(function).Any(s => s.Kind == OpKind.Object && s.Result is { } target &&
                    IsOptions(target.Id) && s.Parts.Any(p => p.Name == "onRequest" && p.Value == method))) return null;
            var value = Receiver(source);
            var saved = Local("responder", value.Type);
            body.Add(Set(saved, value));
            return Get(saved);
        }

        private bool IsOptions(int id) => (optionIds ??= [.. owner.StepsOf(function)
            .Where(s => s.Kind == OpKind.Isolate && s.Operands.Count == 1)
            .Select(s => s.Operands[0]).OfType<Operand.Temp>().Select(t => t.Id)]).Contains(id);

        private bool SaveOptions(Op op)
        {
            if (op.Result is not { } target || !IsOptions(target.Id)) return false;
            var options = isolateOptions[target.Id] = [];
            foreach (var part in op.Parts)
            {
                if (part is not { Kind: PartKind.Member, Name: "units" or "heapBytes" or "onRequest" or "grants" })
                    throw new NotYetException("unknown isolate option");
                var value = Value(part.Value);
                var stored = Local(part.Name, value.Type);
                body.Add(Set(stored, value));
                options[part.Name] = Get(stored);
            }
            return true;
        }

        private IrExpression Isolate(Op op)
        {
            if (op.Target is not Target.One { Function: var run } || !made.TryGetValue(run, out var saved))
                throw new NotYetException("an indirect isolate function");
            IrExpression grants = ArrayOf(IrType.String), heap = ArrayOf(IrType.Number), units = ArrayOf(IrType.Number);
            IrExpression? answer = null;
            if (op.Operands is [Operand.Temp temp] && isolateOptions.TryGetValue(temp.Id, out var options))
            {
                if (options.TryGetValue("grants", out var list)) grants = Option(list, IrType.ArrayOf(IrType.String));
                if (options.TryGetValue("units", out var limit)) units = Option(limit, IrType.Number);
                if (options.TryGetValue("heapBytes", out var size)) heap = Option(size, IrType.Number);
                if (options.TryGetValue("onRequest", out var handler))
                {
                    answer = ArrayCallback(handler, [IrType.String], IrType.String).Function;
                    if (owner.signatures[answer.Type.Index].Parameters.Length == 0)
                        answer = Worker("<>answer", [IrType.String], IrType.String, [answer],
                            (code, held, _) => code.Apply(held[0], []));
                }
            }
            else if (op.Operands.Count > 0) throw new NotYetException("indirect isolate options");
            return Spawn(run, Get(saved), grants, heap, units, answer);
        }

        private IrExpression Option(IrExpression value, IrType type)
        {
            if (type.IsArray && value.Type.IsArray && !value.Type.IsNullable) return Collect(value, type);
            var present = Fit(value, type);
            return Cond(Missing(value), ArrayOf(type.IsArray ? type.ElementType() : type),
                type.IsArray ? present : ArrayOf(type, present));
        }

        // spec: VM-ISO-004(1), TS-ISOLATE-009(3)
        // Only a sender crosses the boundary. The handler stays in the caller.
        private IrExpression Spawn(Function target, IrExpression run, IrExpression grants, IrExpression heap, IrExpression units, IrExpression? answer)
        {
            var lib = owner.library;
            var bytes = IrType.ArrayOf(IrType.U8);
            var supervision = owner.CapabilityType("runIsolated", "Supervision");
            IrExpression? mailbox = null;
            if (answer != null)
            {
                var box = Local("mailbox", owner.CapabilityType("runIsolated", "Mailbox"));
                body.Add(Set(box, RuntimeLibrary.OpenMailbox(box.Type)));
                mailbox = Get(box);
            }
            var entry = Worker("<>entry", [bytes], bytes, mailbox == null ? [run] : [run, RuntimeLibrary.Sender(mailbox)],
                (code, held, _) =>
                {
                    // spec: TS-ISOLATE-004(2). Imports start afresh, before
                    // the caller connects. The entry file never starts again.
                    code.body.AddRange(owner.childStart);
                    if (held.Length == 2)
                    {
                        var ask = code.Worker("<>ask", [IrType.String], IrType.String, [held[1]],
                            (_, caller, args) => lib.AskCaller(caller[0], args[0]));
                        code.body.Add(Do(owner.RuntimeCall("isolates.ts", "connect", IrType.Void, [ask])));
                    }
                    // spec: TS-ISOLATE-002(1). CopyRun saved this literal, so it cannot be Number or String.
                    IrExpression text = code.Apply(held[0], [], known: target);
                    if (text.Type.Kind == IrTypeKind.Task) text = new IrExpression.Await(text);
                    if (text.Type == IrType.Void)
                    {
                        code.body.Add(Do(text));
                        text = new IrExpression.Trap(IrType.String, TrapCode.TypeMismatch, "Expected an isolate result");
                    }
                    return RuntimeLibrary.ResultBytes(code.Fit(text, IrType.String));
                });
            var child = Local("child", supervision);
            body.Add(Set(child, Intrinsic(IntrinsicId.IsolateSpawnGranted, supervision, entry, ArrayOf(IrType.U8),
                lib.SpawnManifest(grants, heap, units))));
            if (mailbox != null)
            {
                var announce = Worker("<>end", [], IrType.I32, [Get(child), mailbox], (code, held, _) =>
                {
                    code.body.Add(Do(lib.AnnounceEnd(held[0], held[1])));
                    return IrScalars.I32(0);
                });
                body.Add(Do(Intrinsic(IntrinsicId.FiberSpawn, IrType.I32, announce)));
                body.Add(Do(lib.AnswerRequests(mailbox, answer!, owner.authority[mailbox.Type.Index])));
            }
            return lib.IsolateResult(Get(child));
        }
    }
}
