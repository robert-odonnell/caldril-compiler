using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-001(2), TS-CLASSVALUE-006(4)
    // A constructor is a closure. Its table answers each operation used on
    // class values once, however many places ask. Calling it without new
    // still enters the throwing closure body.
    private enum ClassAction { Scope, New, SpreadNew, Test, Show, Data, Get, Set, Call, SpreadCall, KeyGet, KeySet }
    private readonly record struct ClassRequest(ClassAction Action, string Name, int Arity, bool WithSite);
    private readonly Dictionary<ClassRequest, int> classEntries = [];
    private readonly Dictionary<Class, int> environmentsOfClasses = [];
    private readonly Dictionary<Class, Place> classSites = [];
    private readonly Queue<(Class Class, ClassRequest Request, int View)> classWork = [];

    private int ClassEntry(ClassRequest request)
    {
        if (classEntries.TryGetValue(request, out var known)) return known;
        var id = views.Count;
        var name = $"<>class{request.Action}{id}";
        var result = request.Action switch
        {
            ClassAction.Test => IrType.Boolean,
            ClassAction.Show => IrType.String,
            _ => Any,
        };
        var parameters = Enumerable.Repeat(Any, request.Arity);
        if (request.WithSite) parameters = parameters.Append(IrType.String);
        views.Add(new(name, [IrShapeMember.Method(name, [.. parameters], result)]));
        foreach (var c in environmentsOfClasses.Keys) classWork.Enqueue((c, request, id));
        foreach (var (error, environment) in errorConstructors)
            InstallErrorEntry(error, environment.Env, environment.At, request, id);
        return classEntries[request] = id;
    }

    private void InstallClassEntry(Class c, ClassRequest request, int view)
    {
        var env = environmentsOfClasses[c];
        var code = new FunctionLowering(this, program.Modules[0].Start);
        if (code.ClassOperation(c, env, request, views[view]) is not { } entry) return;
        InstallEntry(env, view, entry);
    }

    private void InstallEntry(int env, int view, IrFunction entry)
    {
        var method = Reserve();
        functions[method] = entry;
        AttachEntry(env, view, method);
    }

    private void AttachEntry(int index, int view, int method)
    {
        var layout = classes[index];
        classes[index] = layout with
        {
            Conformances = layout.Conformances.Add(new(view, [method]) { Views = [view] }),
        };
    }

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-014(5)
        private IrExpression Dispatch(IrExpression constructor, ClassAction action, string name, IrExpression[] args, IrType result)
        {
            // spec: TS-VALUE-014(1). The same constructor entry can
            // serve several new expressions. Pass the site separately
            // so the constructor never observes an extra argument.
            var site = action is ClassAction.New or ClassAction.SpreadNew && owner.ReadsStacks;
            var view = owner.ClassEntry(new(action, name, args.Length, site));
            var shape = IrType.ShapeOf(view);
            var slot = owner.views[view].Slots[0];
            var value = Fit(constructor, Any);
            var held = action == ClassAction.Show ? Local("constructor", Any) : null;
            var target = new IrExpression.Narrow(held is null ? value : Get(held), shape)
            {
                NullMessage = $"{here}: expected a constructor supporting {action} {name}",
            };
            var supplied = args.Select(a => Fit(a, Any));
            if (site) supplied = supplied.Append(Text(here.ToString()));
            IrExpression call = new IrExpression.ShapeCall(target, slot.Member, [.. supplied], slot.Result);
            if (held is null) return Fit(call, result);
            return new IrExpression.Let(held, value,
                Cond(new IrExpression.HasType(Get(held), shape), call, Text("[Function]")));
        }

        private IrExpression? constructionSite;

        private IrExpression[] ClassArguments(ClassRequest request)
        {
            IrExpression[] args = [.. Enumerable.Range(0, request.Arity).Select(i => Get(Local("arg" + i, Any)))];
            if (request.WithSite) constructionSite = Get(Local("site", IrType.String));
            return args;
        }

        internal IrFunction? ClassOperation(Class c, int env, ClassRequest request, IrShape view)
        {
            var constructor = Get(Local("this", IrType.Of(env)));
            var args = ClassArguments(request);
            var index = owner.ClassIndex(c);
            here = owner.classSites.TryGetValue(c, out var at) ? at : throw new NotYetException("a constructor with no class definition");
            IrExpression? value;
            if (owner.classScopes.TryGetValue(c, out var scope))
                RememberScope(c, new IrExpression.GetField(constructor, 0, scope.Type));
            switch (request.Action)
            {
                case ClassAction.Scope:
                    if (!c.IsMadeAnew) return null;
                    value = ScopeOf(c);
                    break;
                case ClassAction.SpreadNew:
                case ClassAction.New:
                    var instance = Local("instance", IrType.Of(index));
                    body.Add(Set(instance, new IrExpression.InitializeObject(index, [.. InstanceScopes(c)])));
                    if (request.Action == ClassAction.New) Initialize(c, Get(instance), args);
                    else Initialize(c, Get(instance), [], Fit(args[0], IrType.ArrayOf(Any)));
                    value = Get(instance);
                    break;
                case ClassAction.Test:
                    value = InstanceHook(c, args[0]) ?? LocalTest(c, args[0], constructor);
                    break;
                case ClassAction.KeyGet:
                case ClassAction.KeySet:
                    StaticKeyCases(c, args[0], args.Length == 1 ? null : args[1]);
                    value = args.Length == 1 ? new IrExpression.Null(Any) : Fit(False, Any);
                    break;
                case ClassAction.Data:
                    value = StaticData(c);
                    break;
                case ClassAction.Show:
                    value = ClassText(c);
                    break;
                default:
                    value = StaticOperation(c, request.Action, request.Name, args);
                    if (value is null) return null;
                    // spec: TS-VALUE-011(21). A static field can hold a
                    // callback viewed as void. The constructor entry returns
                    // a boxed value even when this implementation has none.
                    if (value.Type == IrType.Void)
                        value = value is IrExpression.CallValue callback ? ObservedVoid(callback) : BoxResult(value);
                    break;
            }
            var result = view.Slots[0].Result;
            body.Add(Return(Fit(value, result)));
            return new(c.Name + "." + view.DebugName, IrFunctionKind.Method, env, view.Slots[0].Parameters.Length, [.. locals], result, [.. body]);
        }
    }
}
