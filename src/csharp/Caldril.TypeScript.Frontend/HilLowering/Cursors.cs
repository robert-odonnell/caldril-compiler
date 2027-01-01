using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Runtime;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<(IrType, string, IrType), int> cursors = [];

    private sealed partial class FunctionLowering
    {
        // The cursor owns a mutable position. The array or table it walks stays live.
        private IrExpression.New Cursor(Op op, IrExpression source, string mode)
        {
            // spec: TS-ITERATION-006(22). Only the present arm creates a cursor.
            if (op.Result?.Type.Shape?.Value.Arms
                .Where(t => t != Caldril.Shapes.Ty.Null && t != Caldril.Shapes.Ty.Undefined).ToArray()
                is not [HilShapes.Builtin { Arguments: [var yielded, ..] } first, .. var others] ||
                others.Any(t => t is not HilShapes.Builtin { Arguments.Length: > 0 } other || other.Name != first.Name))
                throw new NotYetException("an iterator without an item type");
            // The list can be one of several tuples. Its iterator gives an item of any of them.
            return Cursor(source, mode, owner.TypeOf(Caldril.Shapes.Ty.Or([yielded, .. others.Cast<HilShapes.Builtin>().Select(t => t.Arguments[0])])));
        }

        private IrExpression.New Cursor(IrExpression source, string mode, IrType item)
        {
            var key = (source.Type, mode, item);
            if (!owner.cursors.TryGetValue(key, out var env))
            {
                var frame = owner.classes.Count;
                owner.classes.Add(new($"<>cursor{frame}", null, [new("source", source.Type),
                    new("index", IrType.Number), new("last", IrType.Number)], []));
                var id = owner.Reserve();
                env = owner.classes.Count;
                owner.classes.Add(new($"<>advance{id}", null, [new("state", IrType.Of(frame))], [], ClosureBody: id));
                var code = new FunctionLowering(owner, owner.helpers) { here = here };
                owner.functions[id] = code.Advance(env, source.Type, mode, item);
                owner.cursors[key] = env;
            }
            var state = new IrExpression.New(owner.classes[env].Fields[0].Type.Index, null, [source, Num(0), Num(-1)]);
            var resume = new IrExpression.Closure(env, [state], owner.ResumeType().Index);
            return new IrExpression.New(owner.Iterator().Index, null, [resume]);
        }

        // spec: CMP-HIL-016(4)
        private IrFunction Advance(int env, IrType type, string mode, IrType item)
        {
            var self = Local("this", IrType.Of(env));
            var operation = Local("operation", IrType.Number);
            _ = Local("input", Any);
            var state = new IrExpression.GetField(Get(self), 0, owner.classes[env].Fields[0].Type);
            var source = new IrExpression.GetField(state, 0, type);
            var index = new IrExpression.GetField(state, 1, IrType.Number);
            var done = Return(new IrExpression.New(owner.StepType().Index, null, [True, new IrExpression.Null(Any)]));
            body.Add(IrCode.If(Or(Ne(Get(operation), Num(0)), Lt(index, Num(0))), done));
            var entry = Local("entry", IrType.Number);
            IrExpression key, value;
            var tableSource = false;
            // spec: TS-ITERATION-007(11). A string cursor keeps a unit
            // offset. Advance by the width of the point just returned.
            if (type == IrType.String)
            {
                var point = Local("point", IrType.String);
                body.Add(IrCode.If(Not(Lt(index, RuntimeLibrary.UnitLength(source))), done));
                body.Add(Set(point, owner.library.UnitPointAt(source, index)));
                body.Add(new IrStatement.SetField(state, 1, Add(index, RuntimeLibrary.UnitLength(Get(point)))));
                body.Add(Return(new IrExpression.New(owner.StepType().Index, null, [False, Fit(Get(point), Any)])));
                return Finish();
            }
            if (type.IsArray || mode == "array")
            {
                body.Add(Set(entry, Cond(Lt(index, Length(source)), index, Num(-1))));
                key = Get(entry);
                value = type.IsArray ? At(source, Get(entry)) : new IrExpression.ArrayGetObject(source, Get(entry));
            }
            // spec: TS-PATTERN-017(4). Read one group at a time.
            // A missing group can run a default before the next read.
            else if (owner.IsRegex(type, true))
            {
                body.Add(Set(entry, Cond(Lt(index, RegexCall("count", IrType.Number, source)), index, Num(-1))));
                key = Get(entry);
                value = RegexCall("captured", IrType.String.OrNull(), source, key);
            }
            // spec: TS-ITERATION-001(40)
            // A typed cursor reads the shared bytes on each step.
            else if (owner.ByteKind(type) is { } kind && kind.IsTypedArray())
            {
                body.Add(Set(entry, Cond(Lt(index, ByteSize(source)), index, Num(-1))));
                key = Get(entry);
                value = ByteRead(source, kind, Get(entry));
            }
            else
            {
                tableSource = true;
                var table = owner.TableOf(type) ?? throw new NotYetException("an iterator of an open type");
                var last = new IrExpression.GetField(state, 2, IrType.Number);
                body.Add(Set(entry, owner.library.CollectionAdvance(table, source, index, last)));
                key = RuntimeLibrary.CollectionKeyAt(table, source, Get(entry));
                value = table.IsMap ? RuntimeLibrary.CollectionValueAt(table, source, Get(entry)) : key;
            }
            body.Add(IrCode.If(Lt(Get(entry), Num(0)), new IrStatement.SetField(state, 1, Num(-1)), done));
            if (tableSource) body.Add(new IrStatement.SetField(state, 2, RuntimeLibrary.CollectionOrderAt(source, Get(entry))));
            body.Add(new IrStatement.SetField(state, 1, Add(Get(entry), Num(1))));
            var current = mode switch
            {
                "keys" => key,
                "array" or "values" => value,
                _ when item.IsArray => ArrayOf(item.ElementType(), Fit(key, item.ElementType()), Fit(value, item.ElementType())),
                _ => throw new NotYetException("an iterator entry without a pair type"),
            };
            body.Add(Return(new IrExpression.New(owner.StepType().Index, null, [False, Fit(current, Any)])));
            return Finish();

            IrFunction Finish() => new($"<>advance{env}", IrFunctionKind.Closure, env, 2, [.. locals], owner.StepType(), [.. body]);
        }

        private IrExpression Collect(IrExpression source, IrType array, bool readItems = false)
        {
            if (!array.IsArray) throw new NotYetException("a spread without an item type");
            if (owner.TableOf(source.Type) is { } table)
            {
                if (table.IsMap)
                {
                    // spec: TS-LIBRARY-011(23). The entry is a pair even
                    // when the receiving array has open item storage.
                    var pair = array.ElementType();
                    if (pair.IsArray) return owner.library.MapEntries(table, source, pair);
                    if (pair != Any) throw new NotYetException("a map spread without pair storage");
                    return owner.library.MapEntries(table, source, IrType.ArrayOf(Any), array, (v, t) => Fit(v, t));
                }
                source = owner.library.CollectionKeys(table, source);
            }
            // spec: TS-ITERATION-001(40). The spread consumes all
            // elements before another user operation can change the view.
            if (owner.ByteKind(source.Type) is { } kind && kind.IsTypedArray())
                source = ByteSnapshot(source, kind);
            if (owner.IsRegex(source.Type, true)) source = Texts(source);
            if (source.Type == IrType.String)
            {
                // A string iterator yields a whole pair, and advances by its length in units.
                var points = Local("points", IrType.ArrayOf(IrType.String));
                var at = Local("offset", IrType.Number);
                var point = Local("point", IrType.String);
                body.Add(Set(points, ArrayOf(IrType.String)));
                body.Add(Set(at, Num(0)));
                body.Add(While(Lt(Get(at), RuntimeLibrary.UnitLength(source)),
                    Set(point, owner.library.UnitPointAt(source, Get(at))),
                    Do(new IrExpression.ArrayAppend(Get(points), ArrayOf(IrType.String, Get(point)))),
                    Set(at, Add(Get(at), RuntimeLibrary.UnitLength(Get(point))))));
                source = Get(points);
            }
            if (source.Type.IsArray && source.Type != array)
            {
                var input = Local("source", source.Type);
                var result = Local("copy", array);
                var index = Local("index", IrType.Number);
                body.Add(Set(input, source));
                body.Add(Set(result, ArrayOf(array.ElementType())));
                body.Add(Set(index, Num(0)));
                var item = Fit(At(Get(input), Get(index)), array.ElementType(), readItems);
                body.Add(While(Lt(Get(index), Length(Get(input))),
                    Do(new IrExpression.ArrayAppend(Get(result), ArrayOf(array.ElementType(), item))),
                    Set(index, Add(Get(index), Num(1)))));
                return Get(result);
            }
            if (source.Type.IsArray || source.Type.Kind is not (IrTypeKind.Class or IrTypeKind.Shape or IrTypeKind.Object)) return Fit(source, array);
            var opened = OpenIteration(source, false, out var asynchronous);
            if (asynchronous) throw new NotYetException("synchronous use of an async generator");
            var iterator = Local("iterator", opened.Type);
            body.Add(Set(iterator, opened));
            var advance = NextItem(Get(iterator), false);
            var step = Local("step", advance.Type);
            var items = Local("items", array);
            var end = nextLabel++;
            var element = array.ElementType();
            body.Add(Set(items, ArrayOf(element)));
            var value = Fit(StepMember(Get(step), "value"), element);
            var flag = StepMember(Get(step), "done");
            var done = Local("done", flag.Type);
            body.Add(new IrStatement.Labelled(end, [While(True,
                Set(step, advance), Set(done, flag),
                IrCode.If(Truth(Get(done)), new IrStatement.BreakTo(end)),
                Do(new IrExpression.ArrayAppend(Get(items), ArrayOf(element, value))))]));
            return Get(items);
        }
    }
}
