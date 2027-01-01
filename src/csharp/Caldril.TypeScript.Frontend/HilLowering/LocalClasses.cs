using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-007(2), TS-CLASSVALUE-011(7)
    // Layouts belong to the declaration. The brand and captured bindings
    // belong to this evaluation, even after the constructor escapes.
    private sealed record ClassScope(int Slot, IrType Type, Variable[] Variables, Function[] Links, int Constructor, int Parent);
    private readonly Dictionary<Class, ClassScope> classScopes = [];
    private readonly Dictionary<Class, Function[]> classBodies = [];

    private void FindClassBodies()
    {
        FindLocalNames();
        foreach (var group in program.Functions.Where(f => f.Class?.IsMadeAnew == true).GroupBy(f => f.Class!))
        {
            classBodies.Add(group.Key, [.. group]);
            foreach (var method in group) closures.Remove(method);
        }
    }

    private void AddClassScope(Class c, List<IrField> layout)
    {
        var methods = classBodies.GetValueOrDefault(c) ?? [];
        Variable[] variables = [.. methods.SelectMany(f => captures[f]).Distinct()];
        Function[] called = [.. methods.SelectMany(f => links[f]).Distinct()];
        List<IrField> fields = [];
        foreach (var variable in variables) fields.Add(new("capture" + fields.Count, Captured(variable)));
        foreach (var target in called) fields.Add(new("function" + fields.Count, Binding(target)));
        var constructor = fields.Count;
        fields.Add(new("<>constructor", Signature([], IrType.Void)));
        var baseSlot = fields.Count;
        if (Parent(c) is { IsMadeAnew: true } parent) fields.Add(new("<>base", classScopes[parent].Type));
        StaticLayout(c, fields);
        var type = IrType.Of(classes.Count);
        classes.Add(new($"<>scope{type.Index}", null, [.. fields], []));
        classScopes.Add(c, new(layout.Count, type, variables, called, constructor, baseSlot));
        var scope = new IrField(HiddenName(c.Name + ".#scope"), type);
        hiddenFields.Add(scope);
        layout.Add(scope);
        ConstructorEnvironment(c, [new("scope", type)]);
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression InstanceScope(Class c)
        {
            if (function.IsStatic) return ScopeOf(c);
            var scope = owner.classScopes[c];
            return new IrExpression.GetField(Get(self!), scope.Slot, scope.Type);
        }

        private void LocalClass(Op op, Class c)
        {
            var scope = owner.classScopes[c];
            var values = scope.Variables.Select(CaptureValue);
            var context = Local("class", scope.Type);
            List<IrFieldValue> fields = [.. values.Concat(scope.Links.Select(FunctionSlot)).Select((v, i) => new IrFieldValue(i, v))];
            if (owner.Parent(c) is { IsMadeAnew: true } parent)
            {
                var inherited = Dispatch(Value(c.Base!), ClassAction.Scope, "", [], owner.classScopes[parent].Type);
                fields.Add(new(scope.Parent, inherited));
            }
            body.Add(Set(context, new IrExpression.InitializeObject(scope.Type.Index, [.. fields])));
            RememberScope(c, Get(context));
            // A class declaration carries its instance type at the syntax
            // site. The value bound by the following store is its constructor.
            var value = Local("constructor", owner.Signature([], IrType.Void));
            body.Add(Set(value, new IrExpression.Closure(owner.environmentsOfClasses[c], [Get(context)], value.Type.Index)));
            body.Add(new IrStatement.SetField(Get(context), scope.Constructor, Get(value)));
            results[op.Result!.Id] = Get(value);
            if (op.Target is Target.One start) body.Add(Do(Invoke(start.Function, null, [])));
        }

        private IrExpression LocalTest(Class c, IrExpression candidate, IrExpression constructor)
        {
            var index = owner.ClassIndex(c);
            var matches = new IrExpression.InstanceOf(candidate, index);
            if (!owner.classScopes.TryGetValue(c, out var scope)) return matches;
            var obj = new IrExpression.Narrow(candidate, IrType.Of(index));
            return And(matches, Eq(new IrExpression.GetField(obj, scope.Slot, scope.Type),
                new IrExpression.GetField(constructor, 0, scope.Type)));
        }
    }
}
