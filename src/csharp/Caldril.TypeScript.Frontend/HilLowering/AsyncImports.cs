using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // A top-level await stops its importers, but independent imports
    // start in the same turn. The entry runs after all of them finish.
    // spec: CMP-HIL-024(3)
    private IrStatement AsyncImports(List<Module> imports)
    {
        var task = Promise(IrType.Void);
        var pending = new Dictionary<string, IrLocal>(StringComparer.Ordinal);
        List<IrStatement> body = [];
        foreach (var module in imports)
        {
            // spec: CMP-HIL-026(2)
            var start = StartModule(module);
            var waits = module.Requests.Select(request => request.File)
                .OfType<string>().Where(pending.ContainsKey).Distinct(StringComparer.Ordinal).ToList();
            if (!module.Start.IsAsync && waits.Count == 0)
            {
                body.Add(start);
                continue;
            }

            // Enter the module as soon as its own imports finish. An
            // already completed dependency takes no further turn.
            var args = waits.Select((file, i) => new IrLocal(i, file, task)).ToArray();
            var run = Reserve();
            functions[run] = new IrFunction("<>evaluate", IrFunctionKind.Free, null, args.Length, [.. args], task,
                [.. args.Select(Join), start, new IrStatement.Return(null)]) { IsAsync = true, Namespace = [module.File], Span = start.Span };
            var result = new IrLocal(pending.Count, module.File, task);
            body.Add(Set(result, Call(run, task, [.. waits.Select(file => Get(pending[file]))])) with { Span = start.Span });
            pending.Add(module.File, result);
        }

        var id = Reserve();
        functions[id] = new IrFunction("<>imports", IrFunctionKind.Free, null, 0, [.. pending.Values], IrType.Void,
            [.. body, .. pending.Values.Select(Join), new IrStatement.Return(null)]);
        return Do(Call(id, IrType.Void));

        static IrStatement Join(IrLocal task) => Do(new IrExpression.Await(Get(task)));
    }
}
