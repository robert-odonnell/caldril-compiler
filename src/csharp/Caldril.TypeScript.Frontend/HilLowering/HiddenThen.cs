using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using View = Caldril.Shapes.View;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private const string ThenKey = "<>then";
    private int? thenView;

    private int ThenView()
    {
        if (thenView is { } known) return known;
        thenView = views.Count;
        views.Add(new(ThenKey, [IrShapeMember.Method(ThenKey, [], IrType.Boolean)]));
        return thenView.Value;
    }

    // spec: TS-ASYNC-001(69). The same hidden member is visible to
    // promise checks in another module compiled against this one.
    private void PublishThen()
    {
        if (checkThen is { } check)
            functions[check] = new FunctionLowering(this, program.Modules[0].Start).ChecksThen();
        foreach (var index in DataClasses())
        {
            var type = classes[index];
            var field = Array.FindIndex(type.Fields.ToArray(), f => f.Name == "then");
            var method = slots.GetValueOrDefault(index)?.Find(f =>
                f.Member == "then" && f.Kind is FunctionKind.Method or FunctionKind.Getter);
            if (method == null && field < 0) continue;
            var code = new FunctionLowering(this, program.Modules[0].Start);
            var view = ThenView();
            if (!type.Conformances.Any(c => c.Shape == view))
                InstallEntry(index, view, code.ThenEntry(index, field, method));
            if (bindThen is { } reader && thenables.Contains(index) && !type.Conformances.Any(c => c.Shape == reader))
                InstallEntry(index, reader, new FunctionLowering(this, program.Modules[0].Start).ThenEntry(index, field, method, bind: true));
        }
    }

    private int? checkThen;

    private sealed partial class FunctionLowering
    {
        // spec: TS-ASYNC-001(69). A getter can throw or return a
        // non-callable value. Test its result, not its declaration.
        // spec: CMP-HIL-020(9). A declared thenable needs the same
        // lookup, but keeps the callable and its original receiver.
        internal IrFunction ThenEntry(int index, int field, Function? method, bool bind = false)
        {
            var self = Get(Local("this", IrType.Of(index)));
            var name = bind ? BindThen : ThenKey;
            IrExpression absent = bind ? new IrExpression.Null(Any) : False;
            IrExpression present = method switch
            {
                { Kind: FunctionKind.Getter } => Callable(Invoke(method, self, [])),
                null => absent,
                _ => bind ? Bind(null, method) : True,
            };
            if (field >= 0)
            {
                var info = owner.classes[index].Fields[field];
                var callable = Callable(FieldRead(self, field, info, ThenKey));
                present = info.AssignedFlag is { } flag
                    ? Cond(new IrExpression.GetField(self, flag, IrType.Boolean), callable, present) : callable;
            }
            return new(name, IrFunctionKind.Method, index, 0, [.. locals], absent.Type, [Return(present)]);

            IrExpression Bind(IrExpression? member, Function? called) =>
                Fit(new FunctionLowering(owner, function).BoundCall(self, member, called, null, 2), Any);

            IrExpression Callable(IrExpression read)
            {
                if (read.Type == IrType.Void) return new IrExpression.Sequence([Do(read)], absent);
                if (!bind) return new IrExpression.TypeOf(Fit(read, Any), IrTypeOfKind.Function);
                var held = Local("then", read.Type);
                var member = Fit(Get(held), read.Type.Kind == IrTypeKind.Function ? read.Type.NonNull() : Any);
                return new IrExpression.Let(held, read, Cond(Is(Fit(Get(held), Any), IrTypeOfKind.Function),
                    Bind(member, null), absent));
            }
        }

        // spec: TS-ASYNC-001(69). Look through open values and through
        // dictionary storage. An ordinary Map can also have a key called then.
        internal IrFunction ChecksThen()
        {
            var input = Get(Local("value", Any));
            var view = IrType.ShapeOf(owner.ThenView());
            var found = And(new IrExpression.HasType(input, view),
                new IrExpression.ShapeCall(new IrExpression.Narrow(input, view), ThenKey, [], IrType.Boolean));
            body.Add(IrCode.If(found, Return(True)));
            for (var i = 0; i < owner.applications.Count; i++)
            {
                var type = IrType.ConstructedOf(i);
                if (owner.ContainsParameter(type) || owner.TableOf(type) is not { IsMap: true, IsWeak: false } table ||
                    table.Key != IrType.String || table.Value.Kind is not (IrTypeKind.Object or IrTypeKind.Function)) continue;
                var map = new IrExpression.Narrow(input, type);
                var value = owner.library.MapGet(table, map, Text("then"), Presence.OrAbsent);
                body.Add(IrCode.If(And(new IrExpression.HasType(input, type), RuntimeLibrary.IsDictionary(map)),
                    Return(Is(Fit(value, Any), IrTypeOfKind.Function))));
            }
            body.Add(Return(False));
            return new("<>checkThen", IrFunctionKind.Free, null, 1, [.. locals], IrType.Boolean, [.. body]);
        }

        // spec: TS-ASYNC-001(69), TS-ITERATION-001(26)
        private IrExpression PlainAwait(Op op)
        {
            var input = op.Operands[0];
            var value = Value(input);
            if (value.Type.Kind is not (IrTypeKind.Object or IrTypeKind.Shape or IrTypeKind.Class or IrTypeKind.Foreign) &&
                owner.TableOf(value.Type.NonNull()) is not { IsMap: true })
                return Await(value);
            if (PromiseLike(input.TypeOf))
                return Await(ResolvePromise("Promise.resolve", owner.Promise(TypeOf(op.Result!.Type)), [value], true));
            if (input.TypeOf.Shape?.Value.Arms.OfType<View>().Any(v => v.Ordered.Any(m => m.Key.Name == "then")) == true)
                throw new NotYetException("await of a declared user thenable");
            return CheckedAwait(value);
        }

        private bool MayHideThen(IrExpression value) =>
            value.Type.Kind is IrTypeKind.Class or IrTypeKind.Shape or IrTypeKind.Object or IrTypeKind.Foreign ||
            owner.TableOf(value.Type.NonNull()) is { IsMap: true };

        private IrExpression CheckedAwait(IrExpression value) =>
            owner.ThenGetter ? Await(ResolvePromise("Promise.resolve", owner.Promise(value.Type), [value])) :
                Await(WithoutThen(value), checkedThen: true);

        // spec: TS-ASYNC-001(69). Resolution reads then synchronously,
        // but a throwing getter rejects the new promise.
        // spec: CMP-HIL-020(7)
        private IrExpression ResolvePlain(IrType task, IrExpression value)
        {
            var result = task.TaskResult();
            if (!MayHideThen(value))
                return owner.library.PromiseResolve(task, result == IrType.Void ? [] : [Fit(value, result)]);
            if (!owner.ThenGetter)
                return owner.library.PromiseResolve(task, [Fit(WithoutThen(value), result)]);
            var code = new FunctionLowering(owner, function) { here = here };
            var input = Get(code.Local("value", value.Type));
            code.body.Add(Return(code.Fit(code.WithoutThen(input), result)));
            return code.Helper("Promise.resolve", task, [value], false);
        }

        // @caldril-difference TSD-102. Check for a then method hidden by a wider type.
        // spec: TS-ASYNC-001(69). Evaluate once, before publishing the result.
        // spec: CMP-HIL-020(6)
        private IrExpression.Sequence WithoutThen(IrExpression value)
        {
            var saved = Local("awaited", value.Type);
            var found = IrCode.Call(owner.checkThen ??= owner.Reserve(), IrType.Boolean, Fit(Get(saved), Any));
            var check = IrCode.If(found, new IrStatement.Trap(TrapCode.TypeMismatch,
                $"{here}: A promise is given an object whose type does not show that it has a 'then' method."));
            return new IrExpression.Sequence([Set(saved, value), check], Get(saved));
        }
    }
}
