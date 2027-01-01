using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private IrStatement.Throw TypeError(IrExpression message)
    {
        var error = new IrExpression.New(ErrorClass("TypeError"), null, [message, Text("TypeError"), new IrExpression.Null(Any), False]);
        return new(message, new IrExpression.Inject(error, IrType.Of(ErrorClass("Error"))));
    }

    private readonly Dictionary<string, int> errors = new(StringComparer.Ordinal);
    private readonly Dictionary<Class, string> errorBases = [];
    private int errorText;
    private static bool IsError(string? name) => name is "Error" or "TypeError" or "RangeError" or "SyntaxError" or "URIError" or "AggregateError" or "SuppressedError";

    // ThrownObject is the runtime's envelope for a thrown value that is not itself an Error.
    private int ErrorClass(string name)
    {
        if (errors.TryGetValue(name, out var old)) return old;
        int? parent = name == "Error" ? null : ErrorClass("Error");
        // spec: CMP-HIL-002(3). User code and the runtime share one
        // payload hierarchy. The virtual slot calls the runtime HIL body.
        if (parent is null)
        {
            if (RuntimeDefinition("errors.ts", name) is not Operand.Made(var code) ||
                code.Functions.Find(f => f.Member == "toString" && f.Kind == FunctionKind.Method) is not { } method)
                throw new NotYetException("the runtime Error.toString method");
            errorText = IndexOf(method);
        }
        List<IrField> layout = [new("message", IrType.String), new("name", IrType.String), new("cause", Any) { AssignedFlag = 3 }, new("<>given:cause", IrType.Boolean)];
        if (name == "ThrownObject") layout.Add(new("value", Any));
        if (name == "AggregateError") layout.Add(new("errors", IrType.ArrayOf(Any)));
        if (name == "SuppressedError") layout.AddRange([new("error", Any), new("suppressed", Any)]);
        return errors[name] = RuntimeClass("errors.ts", new(name, parent, [.. layout], [errorText]));
    }

    private bool ErrorInstance(int index) => errors.TryGetValue("Error", out var root) && Derives(index, root);

    private sealed partial class FunctionLowering
    {
        private IrExpression Message(IrExpression[] args) => args switch
        {
            [] or [IrExpression.Null { Which: IrAbsence.Undefined }] => Text(""),
            [var message] when message.Type == IrType.String => message,
            [var message] when message.Type.Kind is IrTypeKind.Object or IrTypeKind.String =>
                Cond(Missing(message), Text(""), Fit(message, IrType.String)),
            _ => throw new NotYetException("an error with options or a non-text message"),
        };

        // A JavaScript range error is catchable. Check before entering a helper with narrower limits.
        private void RangeError(IrExpression invalid, string message)
        {
            var error = Error("RangeError", [Text(message)]);
            body.Add(IrCode.If(invalid, new IrStatement.Throw(Text(message), Fit(error, IrType.Of(owner.ErrorClass("Error"))))));
        }

        private IrExpression Caught() => ExceptionValue(caught!);

        private IrExpression ExceptionValue(IrLocal fault)
        {
            var value = Get(fault);
            var box = owner.ErrorClass("ThrownObject");
            return Cond(new IrExpression.InstanceOf(value, box),
                new IrExpression.GetField(new IrExpression.Narrow(value, IrType.Of(box)), 4, Any), Fit(value, Any));
        }

        private void Throw(Op op)
        {
            // Preserve the original trap record, including the child isolate.
            if (op.Operands[0] is Operand.Named named && caughtBindings != null &&
                caughtBindings.TryGetValue(named.Variable, out var original))
                body.Add(new IrStatement.Rethrow(original));
            else ThrowValue(Value(op.Operands[0]));
        }

        private void ThrowValue(IrExpression value)
        {
            var error = IrType.Of(owner.ErrorClass("Error"));
            var thrown = Local("thrown", error);
            var boxed = Fit(value, Any);
            var wrap = new IrExpression.New(owner.ErrorClass("ThrownObject"), null,
                [value.Type == IrType.String ? value : Text("Uncaught exception"), Text(""), new IrExpression.Null(Any), False, boxed]);
            body.Add(Set(thrown, Cond(new IrExpression.InstanceOf(boxed, error.Index),
                new IrExpression.Narrow(boxed, error), Fit(wrap, error))));
            body.Add(new IrStatement.Throw(new IrExpression.GetField(Get(thrown), 0, IrType.String), Get(thrown)));
        }
    }
}
