using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-001(1), TS-CLASSVALUE-002(1)
    // Only ClassIndex can allocate a layout. A class whose evaluation
    // can repeat makes a new constructor when its declaration runs.
    private readonly Dictionary<Class, int> constructors = [];
    private readonly Dictionary<Variable, Class> aliases = [];

    private void FindClassAliases()
    {
        var stores = AllOps.Select(pair => pair.Op)
            .Where(op => op.Kind == OpKind.Store && op.Variable?.Kind == VariableKind.Const)
            .GroupBy(op => op.Variable!).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Operands[0]);
        foreach (var (name, value) in stores)
        {
            var source = value;
            HashSet<Variable> seen = [];
            while (source is Operand.Named binding && seen.Add(binding.Variable) &&
                stores.TryGetValue(binding.Variable, out var next)) source = next;
            if (source is Operand.Made made) aliases[name] = made.Class;
        }
    }

    // spec: CMP-HIL-014(4)
    private int ConstructorEnvironment(Class c, IrField[] captures)
    {
        var id = Reserve();
        var env = classes.Count;
        classes.Add(new($"<>constructor{id}", null, [.. captures], [], ClosureBody: id));
        environmentsOfClasses.Add(c, env);
        foreach (var (request, view) in classEntries) classWork.Enqueue((c, request, view));
        functions[id] = new(c.Name, IrFunctionKind.Closure, env, 0, [new IrLocal(0, "this", IrType.Of(env))], IrType.Void,
            [TypeError(Text("Class constructor requires new"))]);
        return env;
    }

    // The function is shared by all references to this class. Ordinary
    // calls cannot enter the constructor body. Only new allocates this.
    private IrExpression.GetField Constructor(Class c)
    {
        var type = Signature([], IrType.Void);
        if (!constructors.TryGetValue(c, out var field))
        {
            if (c.IsMadeAnew) throw new NotYetException("a local constructor outside its scope");
            var env = ConstructorEnvironment(c, []);
            field = constructors[c] = InitialField($"<>constructor{env}", new IrExpression.Closure(env, [], type.Index));
        }
        return new IrExpression.GetField(State, field, fields[field].Type);
    }

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-014(3)
        private IrExpression.GetField ClassValue(Class c)
        {
            if (c.IsMadeAnew)
                return new IrExpression.GetField(ScopeOf(c), owner.classScopes[c].Constructor, owner.Signature([], IrType.Void));
            RequireClass(c);
            return owner.Constructor(c);
        }

        // A known alias still has a first read, including across imports.
        private Class? NamedClass(Operand source)
        {
            switch (Resolve(source))
            {
                case Operand.Made made: return made.Class;
                case Operand.Named { Variable.Kind: VariableKind.This } when function.IsStatic && StaticReceiver?.IsMadeAnew != true: return StaticReceiver;
                case Operand.Named name when owner.aliases.TryGetValue(name.Variable, out var c):
                    body.Add(Do(Read(name.Variable)));
                    return c;
                default: return null;
            }
        }

        private static IrExpression ClassText(Class c) => Text(c.Called.Length == 0 ? "[class]" : $"[class {c.Called}]");

        private IrExpression ShowArgument(Operand operand)
        {
            if (Resolve(operand) is Operand.Made made)
            {
                RequireClass(made.Class);
                return ClassText(made.Class);
            }
            if (operand.TypeOf.Shape?.Value == Caldril.Shapes.Ty.Function && owner.byName.Count != 0)
                return Dispatch(Value(operand), ClassAction.Show, "", [], IrType.String);
            if (operand.TypeOf.Shape != null && TypeOf(operand.TypeOf).IsShape) return ShowOpen(Value(operand), 0);
            return Show(operand);
        }

        private IrExpression ConstructFrom(Op op, Operand source)
        {
            var spread = SpreadArguments(op);
            var constructor = Value(source);
            return Dispatch(constructor, spread is null ? ClassAction.New : ClassAction.SpreadNew, "",
                spread is null ? Arguments(op) : [spread], TypeOf(op.Result!.Type));
        }

        // spec: CMP-HIL-012(9). A class can inherit the hook. Call it with the constructor on
        // the right of instanceof, even when the method belongs to a base.
        private IrExpression? InstanceHook(Class receiver, IrExpression value) =>
            StaticOperation(receiver, ClassAction.Call, "[Symbol.hasInstance]", [value]);

        private IrExpression InstanceOf(Op op)
        {
            var value = Fit(Value(op.Operands[0]), Any);
            var target = op.Operands[1];
            IrExpression Test(Class c) => new IrExpression.InstanceOf(value, owner.ClassIndex(c));
            if (NamedClass(target) is not { } named)
                return Dispatch(Value(target), ClassAction.Test, "", [value], IrType.Boolean);
            RequireClass(named);
            return InstanceHook(named, value) ?? Test(named);
        }
    }
}
