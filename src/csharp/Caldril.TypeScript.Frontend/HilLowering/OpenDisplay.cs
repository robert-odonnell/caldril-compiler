using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // There is a different string rule at the top level. The last depth still
        // displays a primitive but never follows another reference.
        private IrExpression ShowOpen(IrExpression value, int depth)
        {
            // spec: CMP-HIL-014(5). Request the constructor entry before
            // closing class tables, even for classes held in open values.
            if (owner.byName.Count != 0) owner.ClassEntry(new(ClassAction.Show, "", 0, false));
            for (int i = depth; i <= 4; ++i)
                if (!owner.displays.ContainsKey(i)) owner.displays.Add(i, owner.Reserve());
            return IrCode.Call(owner.displays[depth], IrType.String, Fit(value, Any));
        }

        private IrExpression DisplayFunction(IrExpression source) => owner.byName.Count == 0 ?
            Text("[Function]") : Dispatch(source, ClassAction.Show, "", [], IrType.String);

        internal IrFunction DisplayReader(int depth)
        {
            var source = Get(Local("value", Any));
            void When(IrExpression test, IrExpression text) => body.Add(IrCode.If(test, Return(text)));
            When(Missing(source), Text("undefined"));
            When(Null(source), Text("null"));
            When(Is(source, IrTypeOfKind.String), DisplayString(new IrExpression.Narrow(source, IrType.String), depth));
            When(Is(source, IrTypeOfKind.Boolean), TextOf(new IrExpression.Narrow(source, IrType.Boolean)));
            When(Is(source, IrTypeOfKind.Number), TextOf(new IrExpression.Narrow(source, IrType.Number), true));
            When(Is(source, IrTypeOfKind.BigInt), BigText(new IrExpression.Narrow(source, IrType.BigInt), true));
            When(IsSymbol(source), SymbolText(new IrExpression.Narrow(source, owner.SymbolType())));
            When(Is(source, IrTypeOfKind.Function), DisplayFunction(source));
            // spec: TS-LIBRARY-011(27), TS-ITERATION-007(14).
            // A result is a public pair, even when the private
            // storage happens to be the generator frame.
            if (owner.iterator is { } iterator)
                When(new IrExpression.InstanceOf(source, iterator.Index), Text("[Iterator]"));
            if (owner.asyncIterator is { } asyncIterator)
                When(new IrExpression.InstanceOf(source, asyncIterator.Index), Text("[AsyncIterator]"));
            if (owner.stepType is { } step)
            {
                var pair = new IrExpression.Narrow(source, step);
                When(new IrExpression.InstanceOf(source, step.Index), depth == 4 ? Text("{...}") :
                    Joined([Text("{ value: "), ShowOpen(new IrExpression.GetField(pair, 1, Any), depth + 1),
                        Text(", done: "), TextOf(new IrExpression.GetField(pair, 0, IrType.Boolean)), Text(" }")]));
            }
            if (owner.tasks) When(new IrExpression.HasType(source, IrType.TaskOf(IrType.Void)), Text("[Promise]"));
            // TS-LIBRARY-011. A reviver can create holes, recorded outside the array.
            if (!owner.MayRevive)
            {
                var text = Local("display", Any);
                body.Add(Set(text, Intrinsic(IntrinsicId.RenderValue, Any,
                    source, new IrExpression.Null(Any), Text(""), IrScalars.I32(2), Num(depth))));
                When(Is(Get(text), IrTypeOfKind.String), new IrExpression.Narrow(Get(text), IrType.String));
            }
            When(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, source), OpenList(source, depth));
            if (owner.patterns.TryGetValue(false, out var regex))
                When(new IrExpression.HasType(source, IrType.Of(regex)), TextOf(new IrExpression.Narrow(source, IrType.Of(regex))));
            // spec: TS-ARRAY-015(3), INTRINSIC-013(1). Keep the same display
            // through unknown. Run a view's reads only after the type test.
            void Show(IrType type)
            {
                var outer = body;
                body = [];
                var shown = Display(new IrExpression.Narrow(source, type), depth);
                if (body.Count > 0) shown = new IrExpression.Sequence([.. body], shown);
                body = outer;
                When(new IrExpression.HasType(source, type), shown);
            }
            if (owner.patterns.TryGetValue(true, out var match)) Show(IrType.Of(match));
            if (owner.indicesClass >= 0) Show(IrType.Of(owner.indicesClass));
            foreach (var type in owner.byteTypes.Values) Show(type);
            if (owner.errors.TryGetValue("Error", out var error))
            {
                var receiver = new IrExpression.Narrow(source, IrType.Of(error));
                When(new IrExpression.InstanceOf(source, error),
                    new IrExpression.Call(new IrCallee.Virtual(error, 0, owner.errorText), [receiver], IrType.String));
            }
            for (int i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (!owner.ContainsParameter(type) && owner.TableOf(type) is { IsWeak: false } table)
                    When(new IrExpression.HasType(source, type), ShowTable(table, new IrExpression.Narrow(source, type), depth));
            }
            if (owner.weakReference is { } reference) When(new IrExpression.HasType(source, reference), Text("{}"));
            for (int i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (!owner.ContainsParameter(type) && owner.TableOf(type) is { IsWeak: true } table)
                    When(new IrExpression.HasType(source, type), Text("[" + table.Name + "]"));
            }
            if (owner.date is { } date) When(new IrExpression.HasType(source, date), DateDisplay(Time(new IrExpression.Narrow(source, date))));
            foreach (var id in owner.DataClasses())
            {
                var type = IrType.Of(id);
                var receiver = new IrExpression.Narrow(source, type);
                // spec: TS-LIBRARY-011(40). The fallback for an unnamed
                // class is display text only. Its name remains empty.
                var name = owner.ClassLabel(id);
                if (owner.slots.TryGetValue(id, out var slots) && slots.FindIndex(s =>
                    s.Member == "toString" && s.Kind == Caldril.Hil.FunctionKind.Method) is >= 0 and var slot)
                {
                    if (owner.Result(slots[slot]) != IrType.String || slots[slot].Parameters.Any(p => !p.IsRest && !owner.Parameter(p).IsNullable))
                        throw new NotYetException("displaying a custom conversion");
                    When(new IrExpression.HasType(source, type), Invoke(slots[slot], receiver, [], owner.virtualSlots[id][slot]));
                }
                else When(new IrExpression.HasType(source, type), OpenMembers(id, receiver, name, depth));
            }
            body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, "No display for this value"));
            return new IrFunction("<>display" + depth, IrFunctionKind.Free, null, 1, [.. locals], IrType.String, [.. body]);
        }

        private IrExpression DisplayString(IrExpression value, int depth) => depth == 0 ? value :
            owner.RuntimeCall("json.ts", "stringifyJson", IrType.String, [Fit(value, Any)]);

        private IrExpression OpenList(IrExpression value, int depth)
        {
            if (depth == 4) return Text("[...]");
            var array = new IrExpression.Narrow(value, IrType.Object);
            var parts = Local("items", IrType.ArrayOf(IrType.String));
            var i = Local("index", IrType.Number);
            IrExpression item = ShowOpen(new IrExpression.ArrayGetObject(array, Get(i)), depth + 1);
            if (owner.MayRevive) item = Cond(JsonPresent(value, Get(i)), item, Text("<hole>"));
            return new IrExpression.Sequence([
                Set(parts, ArrayOf(IrType.String)), Set(i, Num(0)),
                While(Lt(Get(i), Length(array)), Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, item))),
                    Set(i, Add(Get(i), Num(1))))],
                Joined([Text("["), owner.library.ArrayJoin(Get(parts), Text(", ")), Text("]")]));
        }

        private IrExpression OpenMembers(int id, IrExpression receiver, string name, int depth)
        {
            if (depth == 4) return Text(name + "{...}");
            var parts = Local("fields", IrType.ArrayOf(IrType.String));
            List<IrStatement> read = [Set(parts, ArrayOf(IrType.String))];
            List<(string, IrStatement)> values = [];
            foreach (var (field, slot) in owner.DataFields(id))
            {
                if (owner.NonPublic(id, field.Name)) continue;
                if (field.Name == "toString" && field.Type.Kind == IrTypeKind.Function)
                    return JoinText(receiver);
                var key = field.Name;
                var label = key.Length > 0 && !char.IsAsciiDigit(key[0]) && key.All(c => char.IsLetterOrDigit(c) || c is '_' or '$')
                    ? Text(key) : DisplayString(Text(key), 1);
                var value = ShowOpen(OwnField(receiver, slot, field, "console.log"), depth + 1);
                var part = Joined([label, Text(": "), value]);
                IrStatement append = Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, part)));
                values.Add((key, field.AssignedFlag is not null ? IrCode.If(Defined(receiver, field), append) : append));
            }
            VisitFields(id, receiver, read, values, (key, item) =>
                Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String,
                    Joined([Label(key), Text(": "), ShowOpen(item, depth + 1)])))));
            return new IrExpression.Sequence([.. read], Cond(Eq(Length(Get(parts)), Num(0)), Text(name + "{}"),
                Joined([Text(name + "{ "), owner.library.ArrayJoin(Get(parts), Text(", ")), Text(" }")])));
        }
    }
}
