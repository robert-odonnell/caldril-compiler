using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-LINK-001(5), TS-FUNCTION-009(13). A conversion
    // returned by a library belongs to that module's state. Publish
    // its zero-argument result on the closure itself.
    private readonly Dictionary<string, int> emptyCalls = new(StringComparer.Ordinal);

    private IrType EmptyEntry(string name)
    {
        if (emptyCalls.TryGetValue(name, out var view)) return IrType.ShapeOf(view);
        var entry = DispatchView("<>empty" + name, 0, false);
        emptyCalls.Add(name, entry.Index);
        return entry;
    }

    private void MarkConversion(string name, int env)
    {
        var view = EmptyEntry(name).Index;
        InstallEntry(env, view, new("<>empty" + name, IrFunctionKind.Method, env, 0,
            [new IrLocal(0, "this", IrType.Of(env))], IrType.Boolean, [Return(True)]));
    }

    private bool? hasConversions;
    private bool ConversionValues => hasConversions ??= program.Modules.Any(m => m.Requests.Count > 0) ||
        AllOps.Any(pair => pair.Op is { Kind: OpKind.Global or OpKind.Read, Name: { } property } &&
            GlobalName(property) is "Number" or "String");

    private sealed partial class FunctionLowering
    {
        // spec: VM-EXEC-017(6), TS-FUNCTION-009(13). A shorter callback
        // signature preserves the closure, but padding the call erases the
        // difference between Number() and Number(undefined). Check the
        // actual function and the original argument count before padding.
        private IrExpression Apply(IrExpression callee, IrExpression[] args,
            bool packed = false, Function? known = null, IrExpression? spread = null)
        {
            var call = PreparedCall(callee, args, packed || spread != null, known);
            if (known != null || packed || spread == null && args.Length != 0) return call;
            if (!owner.ConversionValues) return call;
            var number = call.Type.Kind is IrTypeKind.Number or IrTypeKind.Object;
            var text = call.Type.Kind is IrTypeKind.String or IrTypeKind.Object;
            if (!number && !text) return call;
            var held = Local("callee", call.Callee.Type);
            IrExpression result = call with { Callee = Get(held) };
            if (number) result = Cond(EmptyCall("Number"), Fit(Num(0), call.Type), result);
            if (text) result = Cond(EmptyCall("String"), Fit(Text(""), call.Type), result);
            return new IrExpression.Let(held, call.Callee, result);

            IrExpression EmptyCall(string name)
            {
                var same = new IrExpression.HasType(Fit(Get(held), Any), owner.EmptyEntry(name));
                return spread == null ? same : And(same, Eq(Length(spread), Num(0)));
            }
        }
    }
}
