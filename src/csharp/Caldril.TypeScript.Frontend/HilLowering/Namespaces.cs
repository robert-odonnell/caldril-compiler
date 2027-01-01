using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-MODULE-014(3), TS-MODULE-014(10), TS-MODULE-014(19)
    // Each declaration opens its own exports. Bare and qualified references
    // must keep using the same binding, including in another module.
    private readonly Dictionary<Op, int> opened = [];
    private readonly HashSet<Variable> exported = [];
    private readonly HashSet<Space> reopened = [];
    private readonly Dictionary<(Space, string), int> exportFlags = [];
    private readonly Dictionary<Variable, (Space Space, string Name)> enumBindings = [];

    private readonly Dictionary<Class, Class> qualifiedBases = [];

    private void FindNamespaces()
    {
        HashSet<Space> seen = [];
        foreach (var (_, op) in AllOps)
        {
            foreach (var value in op.Uses.OfType<Operand.Whole>()) FindSpace(value.Space);
            if (op is { Kind: OpKind.Object, Space.Kind: SpaceKind.Enum })
            {
                foreach (var part in op.Parts)
                    if (part.Value is Operand.Named named)
                    {
                        exported.Add(named.Variable);
                        enumBindings[named.Variable] = (op.Space, part.Name!);
                    }
                    else if (part.Value is Operand.Code code) closures.Add(code.Function);
                continue;
            }
            if (op is not { Kind: OpKind.Object, Space.Kind: SpaceKind.Namespace }) continue;
            if (!seen.Add(op.Space)) reopened.Add(op.Space);
            opened.Add(op, fields.Count);
            fields.Add(new(op.Space.Name + "/open" + fields.Count, IrType.Boolean));
            foreach (var part in op.Parts)
                if (part.Value is Operand.Named binding) exported.Add(binding.Variable);
        }

        // A layout can be requested before the code declaring the class is lowered.
        // Follow only names whose export cannot be replaced.
        foreach (var function in program.Functions)
        {
            Dictionary<Operand, Operand> names = [];
            foreach (var op in StepsOf(function))
            {
                if (op is { Kind: OpKind.Read, Operands: [var source], Result: { } name } &&
                    names.GetValueOrDefault(source, source) is Operand.Whole { Space.Kind: SpaceKind.Namespace } ns &&
                    ns.Space.Exports.Find(e => e.Name == op.Name)?.Value is Operand target and (Operand.Made or Operand.Whole))
                    names[name] = target;
                if (op is { Kind: OpKind.Class, Class: { } type })
                {
                    // Checking a library roots layouts before visiting its module initializers.
                    if (project?.CheckingBodies == true) classSites[type] = op.At;
                    if (type.Base is Operand.Temp parent && names.GetValueOrDefault(parent) is Operand.Made made)
                        qualifiedBases[type] = made.Class;
                }
            }
        }
    }

    private sealed partial class FunctionLowering
    {
        // Nested names and class names can be qualified again. A use that
        // needs the object itself still has to materialize it.
        private readonly Dictionary<int, Operand> qualified = [];

        private Operand Resolve(Operand source) =>
            source is Operand.Temp item && qualified.TryGetValue(item.Id, out var name) ? name : source;

        // A later declaration adds keys to the same namespace object.
        private void OpenNamespace(Op op)
        {
            var space = op.Space!;
            if (space.Kind == SpaceKind.Enum)
            {
                foreach (var part in op.Parts)
                    if (part.Value is not Operand.Named)
                        SetEnumExport(space, part.Name!, Value(part.Value));
                return;
            }
            body.Add(new IrStatement.SetField(State, owner.opened[op], True));
            if (!owner.reopened.Contains(space) || !owner.spaceMembers.ContainsKey(space)) return;
            var target = owner.SpaceValue(space);
            foreach (var part in op.Parts)
                if (owner.exportFlags.TryGetValue((space, part.Name!), out var flag))
                    body.Add(new IrStatement.SetField(target, flag, True));
        }

        // spec: TS-ENUM-005(6). Namespace exports are ordinary keys
        // on the shared table. Only enum members create reverse keys.
        private void SetEnumExport(Space space, string name, IrExpression value)
        {
            var table = owner.library.MapOf(IrType.String, Any);
            body.Add(Do(owner.library.MapSet(table, owner.SpaceValue(space), Text(name), Fit(value, Any))));
        }

        private void Export(Op op, Space space)
        {
            foreach (var (declaration, flag) in owner.opened)
            {
                if (declaration.Space != space) continue;
                foreach (var part in declaration.Parts)
                {
                    if (part.Name != op.Name) continue;
                    body.Add(IrCode.If(Not(new IrExpression.GetField(State, flag, IrType.Boolean)),
                        new IrStatement.Trap(TrapCode.NullDeref, $"{here}: FirstValue of {space.Name}.{part.Name}")));
                    if (op.Kind == OpKind.Write)
                    {
                        if (part.Value is not Operand.Named binding || binding.Variable.Kind == VariableKind.Const)
                            throw new NotYetException("replacing a namespace export");
                        Write(binding.Variable, Fit(Value(op.Operands[1]), TypeOf(binding.Variable.Type)));
                    }
                    else if (part.Value is Operand.Whole or Operand.Made)
                    {
                        if (part.Value is Operand.Made made) RequireClass(made.Class);
                        qualified[op.Result!.Id] = part.Value;
                    }
                    else if (part.Value is Operand.Code code)
                        results[op.Result!.Id] = Closure(code.Function);
                    else Gives(op, Value(part.Value));
                    return;
                }
            }
            throw new NotYetException("an unknown namespace export");
        }
    }
}
