using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Modules;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ISOLATE-004(2), TS-ISOLATE-011(2)
        // An entry-file class with no class-time effects only needs its
        // declaration in the child. Its fields run later, once per new.
        private void CheckChild(Function run)
        {
            HashSet<Function> seen = [];
            HashSet<Class> ready = [];
            Stack<Function> pending = new([run]);
            while (pending.TryPop(out var called))
            {
                if (!seen.Add(called)) continue;
                foreach (var step in owner.StepsOf(called))
                {
                    // spec: VM-ISO-009. A helper must see initialized library state too.
                    if (called != run)
                        foreach (var variable in step.Uses.OfType<Operand.Named>().Select(n => n.Variable).Append(step.Variable))
                            if (variable?.Owner.Kind == FunctionKind.Module) ChildBinding(variable);
                    if (step.Kind == OpKind.New && step.Target is not Target.Library)
                    {
                        if (step.Operands is [Operand.Made made]) DeclareClass(made.Class);
                        else if (step.Target is Target.OneOf target && owner.byName.TryGetValue(target.Method, out var cls))
                            DeclareClass(cls);
                        else throw new NotYetException("an indirect user constructor in an isolate");
                    }
                    foreach (var reference in step.Uses.OfType<Operand.Made>()) DeclareClass(reference.Class);
                    if (step.Target is Target.One one) pending.Push(one.Function);
                    if (step.Target is Target.OneOf many)
                        foreach (var target in many.Functions) pending.Push(target);
                    foreach (var code in step.Uses.OfType<Operand.Code>()) pending.Push(code.Function);
                }
            }

            void DeclareClass(Class c)
            {
                // spec: TS-STATIC-002(1). An imported module runs
                // its own class initializers in the child.
                if (!ready.Add(c) || owner.program.Modules.Any(m => m.File == c.File && owner.childModules.Contains(m.Start))) return;
                if (c.File != owner.entryFile)
                    throw new NotYetException($"Caldril cannot initialize '{c.Name}' in the child. Move it to a library file without initialization effects.");
                if (c.IsMadeAnew || c.Fields.Any(f => f.Key is not null) ||
                    c.Functions.Any(f => f.Key is not null) || owner.program.Functions.Any(f => f.Class == c && f.Kind == FunctionKind.Static))
                    throw new NotYetException("a class with initialization in an isolate");
                if (owner.Parent(c) is { } parent) DeclareClass(parent);
                owner.ClassIndex(c);
                body.Add(new IrStatement.SetField(State, owner.ready[c], True));
                foreach (var f in owner.program.Functions.Where(f => f.Class == c && f.Kind is FunctionKind.Fields or FunctionKind.Constructor))
                    pending.Push(f);
            }
        }
    }
}
