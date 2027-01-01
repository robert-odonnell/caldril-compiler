using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASS-013(7), TS-SYNTAX-014(13). A new accessor
    // replaces the whole inherited property, even when only one
    // half was declared. Keep both inherited dispatch slots valid.
    private readonly HashSet<Function> missingAccessors = [];
    private HashSet<string>? setterOnly;

    private bool MayLackGetter(string name) => (setterOnly ??= byName.Values
        .SelectMany(c => c.Functions.Where(f => f.Kind == FunctionKind.Setter && !f.IsStatic &&
            f.Key == null && !c.Functions.Exists(g => !g.IsStatic && g.Kind == FunctionKind.Getter && g.Member == f.Member)))
        .Select(f => f.Member!).ToHashSet(StringComparer.Ordinal)).Contains(name);

    private IEnumerable<Function> MissingAccessors(Class c, List<Function> methods)
    {
        foreach (var method in c.Functions)
        {
            if (method.IsStatic || method.Kind is not (FunctionKind.Setter or FunctionKind.Getter) ||
                method.Key != null || method.Member is not { } name || name.StartsWith('#')) continue;
            var other = method.Kind == FunctionKind.Setter ? FunctionKind.Getter : FunctionKind.Setter;
            if (c.Functions.Exists(f => !f.IsStatic && f.Member == name && f.Kind == other)) continue;
            var inherited = methods.Find(f => f.Member == name && f.Kind == other);
            if (other == FunctionKind.Setter && inherited == null) continue;
            var entry = new Function(-1, c.Name + "." + other + "." + name, other, c.File)
            {
                Class = c, Member = name, Result = TypeRef.Nothing,
            };
            if (other == FunctionKind.Getter) undefinedResults.Add(entry);
            else entry.Parameters.Add(new("value", VariableKind.Parameter, inherited!.Parameters[0].Type, entry));
            missingAccessors.Add(entry);
            yield return entry;
        }
    }

    private sealed partial class FunctionLowering
    {
        // A static lookup stops at the first descriptor as well.
        private static bool StaticAccessor(Class c, string name) => c.Functions.Exists(f =>
            f.IsStatic && f.Member == name && f.Kind is FunctionKind.Getter or FunctionKind.Setter);

        private IrStatement.Throw CannotWrite(string name)
        {
            var message = Text("Cannot write " + name);
            return owner.TypeError(message);
        }

        private IrFunction MissingAccessor(int index)
        {
            body.Add(function.Kind == FunctionKind.Getter ? Return(new IrExpression.Null(Any)) : CannotWrite(function.Member!));
            return new(function.Name, IrFunctionKind.Method, index, function.Parameters.Count, [.. locals], owner.Result(function), [.. body]);
        }

        // The typed entry checks its result. A presence test or a
        // display can instead observe the absent getter as undefined.
        private bool ObserveGetter(Op op, IrExpression target, string name)
        {
            if (op.Result == null || !owner.MayLackGetter(name) || !Observed(op)) return false;
            Gives(op, KeyCall(KeyAction.Read, target, Text(name)), keepStorage: true);
            return true;
        }
    }
}
