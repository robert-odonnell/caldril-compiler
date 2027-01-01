using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-VALUE-014(1), TS-VALUE-002(26). Presence is
        // independent of the value. Get the property only if present.
        private (IrExpression Value, IrExpression Present) Cause(IrExpression[] args)
        {
            if (args.Length < 2) return (new IrExpression.Null(Any), False);
            var options = Local("options", Any);
            var present = Local("hasCause", IrType.Boolean);
            body.Add(Set(options, Fit(args[1], Any)));
            var key = Text("cause");
            body.Add(Set(present, Cond(new IrExpression.IsNull(Get(options)), False,
                KeyCall(KeyAction.Has, Get(options), key))));
            var read = KeyCall(KeyAction.Read, Get(options), key);
            return (Cond(Get(present), read, new IrExpression.Null(Any)), Get(present));
        }

        private IrExpression.New Error(string name, IrExpression[] args)
        {
            if (name == "SuppressedError")
            {
                if (args.Length < 2) throw new NotYetException("a suppressed error without both values");
                return new(owner.ErrorClass(name), null,
                    [Message(args[2..]), Text(name), new IrExpression.Null(Any), False, Fit(args[0], Any), Fit(args[1], Any)]);
            }
            var aggregate = name == "AggregateError";
            if (aggregate && args.Length == 0) throw new NotYetException("an aggregate error without its errors");
            var options = aggregate ? args[1..] : args;
            var message = Message(options.Length == 0 ? [] : [options[0]]);
            var cause = Cause(options);
            var type = owner.ErrorClass(name);
            if (!aggregate) return new(type, null, [message, Text(name), cause.Value, cause.Present]);
            var array = IrType.ArrayOf(Any);
            var list = args[0].Type == array ? owner.library.ArrayCopy(args[0]) : Collect(args[0], array);
            return new(type, null, [message, Text(name), cause.Value, cause.Present, list]);
        }

        // spec: TS-CLASS-009(1). Reuse the constructor's field values
        // on the instance supplied by the derived class.
        private void ErrorBase(string name, IrExpression target, IrExpression[] args, IrExpression? spread)
        {
            if (spread is not null)
                args = name is "AggregateError" or "SuppressedError"
                    ? [Supplied(spread, 0), Supplied(spread, 1), Supplied(spread, 2)]
                    : [Supplied(spread, 0), Supplied(spread, 1)];
            var fields = Error(name, args).Arguments;
            body.Add(new IrStatement.SetField(target, 0, fields[0]));
            body.Add(new IrStatement.SetField(target, 1, fields[1]));
            // spec: CMP-IR-036(2). An absent cause leaves the field unset.
            body.Add(IrCode.If(fields[3], new IrStatement.SetField(target, 2, fields[2]),
                new IrStatement.SetField(target, 3, True)));
            for (int i = 4; i < fields.Length; ++i)
                body.Add(new IrStatement.SetField(target, i, fields[i]));
            if (owner.ReadsStacks) body.Add(SaveStack(target, name));
        }
    }
}
