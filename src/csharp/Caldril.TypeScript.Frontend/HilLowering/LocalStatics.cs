using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-011(32). A static block runs with the new
    // constructor already bound, before the next field initializer.
    private readonly Dictionary<Variable, Class> localNames = [];
    private readonly Dictionary<(Class, string), int> localStatics = [];

    private void FindLocalNames()
    {
        foreach (var f in program.Functions)
        {
            Dictionary<int, Class> declared = [];
            foreach (var op in StepsOf(f))
            {
                if (op is { Kind: OpKind.Class, Class: { IsMadeAnew: true } c, Result: { } result }) declared[result.Id] = c;
                if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } name, Operands: [Operand.Temp value] } &&
                    declared.TryGetValue(value.Id, out var type)) localNames[name] = type;
            }
        }
        FindFactoryBases();
    }

    private void StaticLayout(Class c, List<IrField> layout)
    {
        foreach (var field in c.Fields.Where(f => f.IsStatic))
        {
            var index = localStatics[(c, field.Name)] = layout.Count;
            layout.Add(new(field.Name, TypeOf(field.Type)) { AssignedFlag = index + 1 });
            layout.Add(new("<>set" + index, IrType.Boolean));
        }
    }

    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<Class, IrExpression> localScopes = [];

        private IrExpression ScopeOf(Class c)
        {
            if (function.IsStatic && function.Class == c && self is not null) return Get(self);
            if (localScopes.TryGetValue(c, out var context)) return context;
            throw new NotYetException("a class binding outside its evaluation");
        }

        private IEnumerable<IrFieldValue> InstanceScopes(Class c)
        {
            for (var next = c; next is not null; next = owner.Parent(next))
                if (next.IsMadeAnew) yield return new(owner.classScopes[next].Slot, BaseScope(c, next));
        }

        private void RememberScope(Class c, IrExpression context)
        {
            localScopes[c] = context;
            if (owner.Parent(c) is { IsMadeAnew: true } parent)
                RememberScope(parent, new IrExpression.GetField(context, owner.classScopes[c].Parent, owner.classScopes[parent].Type));
        }

        private IrExpression LocalStatic(Class receiver, Class c, string name, ClassAction action, int slot, IrExpression[] args)
        {
            var scope = BaseScope(receiver, c);
            var field = owner.classes[scope.Type.Index].Fields[slot];
            if (action == ClassAction.Set)
            {
                if (receiver == c) body.AddRange(FieldWrite(scope, slot, field, Fit(args[0], field.Type)));
                else
                {
                    if (receiver.IsMadeAnew) throw new NotYetException("writing an inherited local static field");
                    var own = owner.OwnStatic(receiver, name, field.Type);
                    body.AddRange(FieldWrite(State, own, owner.fields[own], Fit(args[0], field.Type)));
                    RememberStatic(receiver, name, own);
                }
                return new IrExpression.Null(Any);
            }
            var value = FieldRead(scope, slot, field, here.ToString());
            value = Inherited(receiver, value);

            IrExpression Inherited(Class child, IrExpression fallback)
            {
                if (child == c) return fallback;
                var from = Inherited(owner.Parent(child)!, fallback);
                if (child.IsMadeAnew) return from;
                var own = owner.OwnStatic(child, name, field.Type);
                return Cond(new IrExpression.GetField(State, own + 1, IrType.Boolean),
                    new IrExpression.GetField(State, own, field.Type), from);
            }

            return value;
        }
    }
}
