using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<string, IrType> namespacesOfLibrary = new(StringComparer.Ordinal);

    // spec: TS-LIBRARY-010(5). A checked global has one identity
    // whether reached by its own name or through globalThis.
    private static string GlobalName(string name) =>
        name.StartsWith("globalThis.", StringComparison.Ordinal) ? name[11..] :
        name.StartsWith("typeof globalThis.", StringComparison.Ordinal) ? name[18..] : name;

    private IrType LibraryObject(string name)
    {
        if (namespacesOfLibrary.TryGetValue(name, out var type)) return type;
        type = IrType.Of(classes.Count);
        classes.Add(new("<>" + name, null, [], []));
        return namespacesOfLibrary[name] = type;
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression.GetField LibraryValue(string name)
        {
            if (!owner.globalConversions.TryGetValue(name, out var slot))
            {
                var type = owner.LibraryObject(name);
                slot = owner.LibrarySlot(name, new IrExpression.InitializeObject(type.Index, []));
            }
            return new(State, slot, owner.fields[slot].Type);
        }

        // spec: TS-PATTERN-026(4). Taking log out of console keeps one
        // function identity. Its rest argument can hold any displayed value.
        private IrExpression.GetField ConsoleMethod(string name)
        {
            if (!owner.globalConversions.TryGetValue(name, out var slot))
            {
                var worker = new FunctionLowering(owner, function) { here = here };
                var code = owner.Reserve();
                var env = owner.classes.Count;
                owner.classes.Add(new("<>" + name, null, [], [], ClosureBody: code));
                worker.Local("this", IrType.Of(env));
                var input = IrType.ArrayOf(Any);
                var items = Get(worker.Pack(input, "values"));
                var parts = worker.Local("parts", IrType.ArrayOf(IrType.String));
                var at = worker.Local("index", IrType.Number);
                var shown = worker.ShowOpen(At(items, Get(at)), 0);
                var line = owner.library.ArrayJoin(Get(parts), Text(" "));
                owner.functions[code] = new IrFunction("<>" + name, IrFunctionKind.Closure, env, 1,
                    [.. worker.locals], IrType.Void, [.. worker.body,
                        Set(parts, ArrayOf(IrType.String)), Set(at, Num(0)),
                        While(Lt(Get(at), Length(items)),
                            Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, shown))),
                            Set(at, Add(Get(at), Num(1)))),
                        Do(owner.library.ConsoleLine(WellFormed(line), name == "console.error")), new IrStatement.Return(null),
                    ]);
                var type = owner.Signature([input], IrType.Void, true);
                slot = owner.LibrarySlot(name, new IrExpression.Closure(env, [], type.Index));
            }
            return new(State, slot, owner.fields[slot].Type);
        }

        private bool ReadLibraryObject(Op op, IrExpression target, string name)
        {
            if (op.Kind is not (OpKind.Read or OpKind.ReadAt)) return false;
            if (op.Operands is [var source] && owner.LibraryAlias(function, source) == "Date" && name is "now" or "parse" or "UTC")
            {
                Gives(op, Conversion("Date." + name), keepStorage: true);
                return true;
            }
            // spec: CMP-HIL-022(1), CMP-HIL-005(3). For a function
            // passed as a value, verify the actual constructor identity.
            if (op.Operands is [var constructor] && target.Type.Kind == IrTypeKind.Function &&
                Caldril.TypeScript.Runtime.RuntimeLibrary.Constants.TryGetValue("Number." + name, out var constant))
            {
                Gives(op, owner.LibraryAlias(function, constructor) == "Number" ? Num(constant) :
                    Cond(Eq(Fit(target, Any), Fit(Conversion("Number"), Any)), Num(constant),
                        new IrExpression.Trap(IrType.Number, Caldril.Bytecode.TrapCode.TypeMismatch, $"{here}: expected Number constructor")));
                return true;
            }
            if (owner.namespacesOfLibrary.TryGetValue("globalThis", out var global) && target.Type == global)
            {
                Gives(op, Global(name), keepStorage: true);
                return true;
            }
            if (owner.namespacesOfLibrary.TryGetValue("Object", out var obj) && target.Type == obj && name == "is")
            {
                Gives(op, Conversion("Object.is"), keepStorage: true);
                return true;
            }
            if (owner.namespacesOfLibrary.TryGetValue("JSON", out var json) && target.Type == json && name is "stringify" or "parse")
            {
                Gives(op, Conversion("JSON." + name), keepStorage: true);
                return true;
            }
            if (owner.namespacesOfLibrary.TryGetValue("Math", out var math) && target.Type == math)
            {
                Gives(op, Global("Math." + name), keepStorage: true);
                return true;
            }
            if (owner.namespacesOfLibrary.TryGetValue("Console", out var console) && target.Type == console &&
                name is "log" or "info" or "debug" or "error" or "warn")
            {
                Gives(op, ConsoleMethod("console." + name), keepStorage: true);
                return true;
            }
            return false;
        }
    }
}
