using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASS-027(1), TS-CLASS-027(2)
    // Each declaration owns storage. Dispatch through a base or through
    // an interface must still reach the most derived getter and setter.
    private readonly Dictionary<Function, int> backing = [];
    private readonly HashSet<(int Class, int Slot)> autoFields = [];
    private readonly Dictionary<(Class Class, string Name), int> autoBacking = [];

    private IEnumerable<Function> AccessorMethods(Class c)
    {
        foreach (var field in c.Fields.Where(f => f.IsAccessor && !f.IsStatic))
        {
            var at = autoBacking[(c, field.Name)];
            foreach (var kind in new[] { FunctionKind.Getter, FunctionKind.Setter })
            {
                var entry = new Function(-1, c.Name + "." + kind + "." + field.Name, kind, c.File)
                {
                    Class = c, Member = field.Name,
                    Result = kind == FunctionKind.Getter ? field.Type : TypeRef.Nothing,
                };
                if (kind == FunctionKind.Setter) entry.Parameters.Add(new("value", VariableKind.Parameter, field.Type, entry));
                backing.Add(entry, at);
                yield return entry;
            }
        }
    }

    private sealed partial class FunctionLowering
    {
        private IrFunction AutoMethod(int slot)
        {
            var index = owner.ClassIndex(function.Class!);
            var field = owner.classes[index].Fields[slot];
            var receiver = Get(self!);
            if (function.Kind == FunctionKind.Getter)
                body.Add(Return(RawRead(receiver, slot, field, function.Name)));
            else body.AddRange(RawWrite(receiver, slot, field, Get(variables[function.Parameters[0]])));
            return new(function.Name, IrFunctionKind.Method, index, function.Parameters.Count, [.. locals], owner.Result(function), [.. body]);
        }

        // spec: TS-CLASS-027(1), CMP-HIL-012(4). `super.v` is the accessor of the base, not the one that
        // overrides it: through the virtual table a setter would call itself.
        private Function? SuperAccessor(string name, bool write)
        {
            var home = function;
            while (home is { Kind: FunctionKind.Arrow, Within: { } outer }) home = outer;
            if (home.IsStatic || home.Class == null) return null;
            var kind = write ? FunctionKind.Setter : FunctionKind.Getter;
            for (var c = owner.Parent(home.Class); c != null; c = owner.Parent(c))
                if (owner.backing.Keys.FirstOrDefault(f => f.Class == c && f.Kind == kind && f.Member == name) is { } found) return found;
                else if (c.Functions.Find(f => !f.IsStatic && f.Kind == kind && f.Member == name) is { } declared) return declared;
            return null;
        }

        private IrExpression.Call AutoCall(IrExpression target, string name, IrExpression? value)
        {
            var index = target.Type.Index;
            var methods = owner.slots[index];
            var kind = value is null ? FunctionKind.Getter : FunctionKind.Setter;
            var slot = methods.FindIndex(m => m.Kind == kind && m.Member == name);
            if (slot < 0) throw new NotYetException("a missing accessor");
            return Invoke(methods[slot], target, value is null ? [] : [value], owner.virtualSlots[index][slot]);
        }
    }
}
