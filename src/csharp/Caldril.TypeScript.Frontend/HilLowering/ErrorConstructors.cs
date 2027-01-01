using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<string, (int Env, Place At)> errorConstructors = new(StringComparer.Ordinal);

    // spec: TS-CLASSVALUE-005(3). Use the same constructor wherever
    // a library error is called, constructed or tested by instanceof.
    private void RegisterErrorConstructor(string name, int env, Place at)
    {
        errorConstructors.Add(name, (env, at));
        foreach (var (request, view) in classEntries) InstallErrorEntry(name, env, at, request, view);
    }

    private void InstallErrorEntry(string name, int env, Place at, ClassRequest request, int view)
    {
        var worker = new FunctionLowering(this, program.Modules[0].Start);
        if (worker.ErrorOperation(name, env, at, request, views[view]) is { } entry)
            InstallEntry(env, view, entry);
    }

    // spec: TS-OBJECT-009(8). A call through Error uses slot zero.
    // A user method can also have optional parameters of its own.
    private int ErrorTextSlot(int index, List<Function> methods)
    {
        if (methods.Find(m => m.Member == "toString" && m.Kind == FunctionKind.Method) is not { } method)
            return errorText;
        var id = Reserve();
        functions[id] = new FunctionLowering(this, method).ErrorText(index);
        return id;
    }

    private sealed partial class FunctionLowering
    {
        internal IrFunction ErrorText(int index)
        {
            here = function.At;
            var receiver = Get(Local("this", IrType.Of(index)));
            var text = Fit(Invoke(function, receiver, []), IrType.String);
            return new("toString", IrFunctionKind.Method, index, 0, [.. locals], IrType.String, [Return(text)]);
        }

        internal IrFunction? ErrorOperation(string name, int env, Place at, ClassRequest request, IrShape view)
        {
            here = at;
            Local("this", IrType.Of(env));
            var args = ClassArguments(request);
            if (request.Action == ClassAction.SpreadNew)
            {
                var pack = Fit(args[0], IrType.ArrayOf(Any));
                args = [Supplied(pack, 0), Supplied(pack, 1)];
            }
            IrExpression? value = request.Action switch
            {
                ClassAction.New or ClassAction.SpreadNew when args.Length <= 2 => SourceError(name, args),
                ClassAction.Test => new IrExpression.InstanceOf(args[0], owner.ErrorClass(name)),
                _ => null,
            };
            if (value == null) return null;
            var result = view.Slots[0].Result;
            body.Add(Return(Fit(value, result)));
            return new(name + "." + view.DebugName, IrFunctionKind.Method, env, view.Slots[0].Parameters.Length, [.. locals], result, [.. body]);
        }
    }
}
