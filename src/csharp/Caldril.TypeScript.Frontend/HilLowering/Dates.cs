using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // Dates have identity even when they carry the same instant. The HIL
    // also needs a NaN state for a date outside the calendar.
    private IrType? date;
    // spec: TS-LINK-007(3). A linked runtime and all its clients share one Date layout.
    private IrType DateType() => date ??= IrType.Of(RuntimeClass("date.ts",
        new("DateValue", null, [new("milliseconds", IrType.Number)], [])));

    private sealed partial class FunctionLowering
    {
        private static readonly string[] Parts = ["FullYear", "Month", "Date", "Hours", "Minutes", "Seconds", "Milliseconds", "Day"];

        private IrExpression Calendar(string method, IrType type, params IrExpression[] args) =>
            owner.RuntimeCall("date.ts", method, type, [.. args]);

        private static IrExpression.GetField Time(IrExpression date) => new IrExpression.GetField(date, 0, IrType.Number);

        private static IrExpression Clip(IrExpression value) =>
            Cond(And(Ge(value, Num(-8.64e15)), Le(value, Num(8.64e15))), Add(Trunc(value), Num(0)), Num(double.NaN));

        // spec: TS-DATE-001(7). A failed parse produces an invalid
        // date. Only an operation such as toISOString throws for it.
        private IrExpression ParseDate(IrExpression text) =>
            Calendar("parseCalendar", IrType.Number, text);

        // spec: TS-DATE-001(7), CONTRACT-SERVICE-002. Read the granted
        // UTC clock exactly once. Elapsed time cannot supply a date.
        private IrExpression WallTime() =>
            owner.RuntimeCall("clock.ts", "wallMs", IrType.Number, []);

        private IrExpression CurrentDateText() => Calendar("dateText", IrType.String, WallTime(), Text("toString"));

        private IrExpression.New NewDate(IrExpression[] args)
        {
            if (args.Length == 0) return new IrExpression.New(owner.DateType().Index, null, [WallTime()]);
            var arg = args[0];
            var ms = args.Length > 1 ? Utc(args) :
                arg.Type == owner.date ? Time(arg) :
                arg.Type == IrType.String ? ParseDate(arg) :
                arg.Type == IrType.Number ? Clip(arg) :
                arg.Type.Kind == IrTypeKind.Object ? Cond(Is(arg, IrTypeOfKind.String), ParseDate(Fit(arg, IrType.String)), Clip(Fit(arg, IrType.Number))) :
                throw new NotYetException("a date from another value");
            return new IrExpression.New(owner.DateType().Index, null, [ms]);
        }

        // spec: TS-DATE-001(7). Only omitted fields get defaults.
        // An explicit undefined converts to NaN.
        private IrExpression UtcPack(IrExpression pack)
        {
            IrExpression Field(int index, double fallback) =>
                Cond(Lt(Num(index), Length(pack)), OpenNumber(At(pack, Num(index))), Num(fallback));
            return Utc([Field(0, double.NaN), Field(1, 0), Field(2, 1), Field(3, 0),
                Field(4, 0), Field(5, 0), Field(6, 0)]);
        }

        private IrExpression Utc(IrExpression[] args)
        {
            if (args.Any(a => a.Type != IrType.Number)) throw new NotYetException("calendar fields needing conversion");
            IrExpression[] fields = [Num(double.NaN), Num(0), Num(1), Num(0), Num(0), Num(0), Num(0), True];
            Array.Copy(args, fields, Math.Min(7, args.Length));
            return Calendar("calendar", IrType.Number, fields);
        }

        private IrExpression DateDisplay(IrExpression ms) =>
            Cond(Ne(ms, ms), Text("Invalid Date"), Calendar("iso", IrType.String, ms));

        private IrExpression DateJson(IrExpression ms) =>
            Cond(Ne(ms, ms), new IrExpression.Null(Any, IrAbsence.Null), Fit(Calendar("iso", IrType.String, ms), Any));

        // spec: TS-DATE-001(7), TS-DATE-001(23)
        private IrExpression DateCall(Op op, string name, IrExpression[] args)
        {
            if (name == "now") return WallTime();
            if (name == "UTC") return Utc(args);
            if (name == "parse" && args is [var text] && text.Type == IrType.String) return ParseDate(text);
            if (op.Operands is not [var target] || target is Operand.Outside) throw new NotYetException("Date." + name);
            return DateMember(Receiver(target), name, args);
        }

        private IrExpression DateMember(IrExpression value, string name, IrExpression[] args)
        {
            if (value.Type != owner.date) throw new NotYetException("a date method on another receiver");
            var ms = Time(value);
            var invalid = Ne(ms, ms);
            if (name is "getTime" or "valueOf") return ms;
            if (name == "getTimezoneOffset") return Cond(invalid, ms, Num(0));
            if (name == "toJSON") return DateJson(ms);
            if (name == "toISOString")
            {
                RangeError(invalid, "Invalid time value");
                return Calendar("iso", IrType.String, ms);
            }
            if (name is "toString" or "toUTCString" or "toDateString" or "toTimeString")
                return Calendar("dateText", IrType.String, ms, Text(name));
            if (name.StartsWith("get", StringComparison.Ordinal) || name.StartsWith("set", StringComparison.Ordinal))
            {
                var part = Array.IndexOf(Parts, name[3..].StartsWith("UTC", StringComparison.Ordinal) ? name[6..] : name[3..]);
                if (part >= 0 && name[0] == 'g')
                    return Cond(invalid, ms, Calendar("part", IrType.Number, ms, Num(part)));
                if (part is >= 0 and < 7 || name == "setTime")
                {
                    if (args.Length == 0 || args.Any(a => a.Type != IrType.Number)) throw new NotYetException("a date setter needing conversion");
                    var updated = part < 0 ? Clip(args[0]) : UpdateDate(ms, part, args);
                    body.Add(new IrStatement.SetField(value, 0, updated));
                    return ms;
                }
            }
            throw new NotYetException("Date." + name);
        }

        private IrExpression UpdateDate(IrExpression ms, int part, IrExpression[] args)
        {
            var invalid = Ne(ms, ms);
            var current = Cond(invalid, Num(0), ms);
            IrExpression[] fields = [.. Enumerable.Range(0, 7).Select(i =>
                Calendar("part", IrType.Number, current, Num(i))), False];
            Array.Copy(args, 0, fields, part, Math.Min((part < 3 ? 3 : 7) - part, args.Length));
            var updated = Calendar("calendar", IrType.Number, fields);
            return part == 0 ? updated : Cond(invalid, ms, updated);
        }
    }
}
