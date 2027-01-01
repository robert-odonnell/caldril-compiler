using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // An open value keeps its original class. Build readers after the last function has
    // contributed its layouts. Only a successful class test permits reading its fields.
    private readonly Dictionary<int, int> displays = [];
    private (int Env, int Body, IrType Signature)? jsonReader;

    private bool NonPublic(int id, string name) =>
        nonPublic.TryGetValue(id, out var names) && names.Contains(name);

    // TS-JSON-002(4). Only closed, ordered data layouts can dispense with
    // property reads. Copies, optional keys and accessors have live state.
    private void DescribeData()
    {
        foreach (var id in DataClasses())
        {
            var layout = classes[id];
            // A runtime layout stores implementation state. Its public
            // conversion can differ from a walk of the physical fields.
            if (layout.Base != null || IsModule(id) || runtimeLayouts.ContainsValue(id) || layout.IsLiteral && (HasCopies || orderedCopies.Contains(id) ||
                openCopies.Contains(id) || literalKeys.ContainsKey(id))) continue;
            var data = DataFields(id).Where(pair => !NonPublic(id, pair.Field.Name)).ToArray();
            if (data.Length == 0 || !data.Select(pair => pair.Slot).SequenceEqual(data.Select(pair => pair.Slot).Order()) ||
                data.Any(pair => pair.Field.AssignedFlag != null || pair.Field.Name.Length == 0 ||
                    accessorNames.Contains(pair.Field.Name) || pair.Field.Name is "toJSON" or "toString" ||
                    pair.Field.Type != IrType.Number && pair.Field.Type != IrType.Boolean && !pair.Field.Type.IsReference) ||
                slots.TryGetValue(id, out var methods) && methods.Any(m => m.Member is "toJSON" or "toString" ||
                    m.Kind is Caldril.Hil.FunctionKind.Getter or Caldril.Hil.FunctionKind.Setter)) continue;
            var display = data.All(pair => !char.IsAsciiDigit(pair.Field.Name[0]) &&
                pair.Field.Name.All(ch => char.IsLetterOrDigit(ch) || ch is '_' or '$'));
            var named = data.Select(pair => pair.Slot).ToHashSet();
            classes[id] = layout with { JsonData = true, DisplayPrefix = display ? ClassLabel(id) : null,
                Fields = [.. layout.Fields.Select((field, slot) => named.Contains(slot) ? field with { OutputMember = true } : field)] };
        }
    }

    private void OpenReaders()
    {
        if (jsonReader is { } reader)
            functions[reader.Body] = new FunctionLowering(this, program.Modules[0].Start).JsonReader(reader.Env);
        foreach (var (depth, id) in displays.ToArray())
            functions[id] = new FunctionLowering(this, program.Modules[0].Start).DisplayReader(depth);
    }

    private IEnumerable<(IrField Field, int Slot)> DataFields(int id)
    {
        var fields = classes[id].Fields;
        List<(IrField Field, int Slot)> data = [];
        for (int i = 0; i < fields.Length; ++i)
        {
            var field = fields[i];
            // spec: TS-CLASS-029(4). An auto-accessor lives on the
            // prototype. Its backing slot is never an own data field.
            if (!autoFields.Contains((id, i)) && TextField(id, i, field)) data.Add((field, i));
            if (field.AssignedFlag is { } flag) i = flag;
        }
        if (definitionOrders.TryGetValue(id, out var order))
            return data.OrderBy(pair => FunctionLowering.KeyIndex(pair.Field.Name))
                .ThenBy(pair => order.IndexOf(pair.Field.Name));
        return IsModule(id) ? data : data.OrderBy(pair => FunctionLowering.KeyIndex(pair.Field.Name));
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ARRAY-015(3)
        // Erasing a match or its indices to unknown does not change its array tag.
        private IrExpression ArrayTest(IrExpression candidate)
        {
            var type = candidate.Type.NonNull();
            if (owner.IsRegex(type, true) || owner.IsIndices(type)) return Not(new IrExpression.IsNull(candidate));
            var value = Fit(candidate, Any);
            var array = Intrinsic(IntrinsicId.IsArray, IrType.Boolean, value);
            if (type.Kind != IrTypeKind.Object) return array;
            return Or(array, Or(new IrExpression.HasType(value, owner.RegexClass(true)),
                new IrExpression.HasType(value, owner.IndicesClass())));
        }

        private IrExpression.Let ReadJson(IrExpression value, IrExpression? names = null, IrExpression? visit = null)
        {
            if (owner.jsonReader is null)
            {
                owner.RequestKey(KeyAction.Read, null, dataOnly: true);
                var index = owner.Reserve();
                var env = owner.classes.Count;
                owner.KeySlot(KeyAction.Read, here, out _);
                owner.KeySlot(KeyAction.Keys, here, out _);
                var signature = owner.Signature([Any, IrType.String.OrNull(), IrType.Number], Any);
                owner.classes.Add(new("<>jsonReader", null, [], [], ClosureBody: index));
                owner.jsonReader = (env, index, signature);
            }
            var reader = owner.jsonReader.Value;
            var parts = new IrExpression.Closure(reader.Env, [], reader.Signature.Index);
            var output = IrType.String.OrNull();
            var text = Local("json", output);
            var call = visit != null ? owner.RuntimeCall("json.ts", "stringifyReplaced", output,
                [Fit(value, Any), parts, visit]) :
                owner.RuntimeCall("json.ts", names == null ? "stringifyOpen" : "stringifyOpenNamed", output,
                names == null ? [Fit(value, Any), parts] : [Fit(value, Any), parts, Fit(names, names.Type.OrNull())]);
            return new IrExpression.Let(text, call, Cond(Null(Get(text)),
                new IrExpression.Trap(output, TrapCode.TypeMismatch, $"{here}: value cannot be written as JSON"), Get(text)));
        }

        // The writer asks for toJSON(key), the keys and each property. It keeps the
        // original identity on its path so aliases do not hide a cycle.
        internal IrFunction JsonReader(int env)
        {
            Local("this", IrType.Of(env));
            var source = Get(Local("value", Any));
            var key = Get(Local("key", IrType.String.OrNull()));
            var mode = Get(Local("mode", IrType.Number));
            var name = new IrExpression.Narrow(key, IrType.String);
            // TS-JSON-002(4). Neither an explicit name list nor a replacer
            // can opt private storage back into the public property walk.
            foreach (var id in owner.DataClasses())
            {
                // Use the same most-derived-first dispatch as the conversion methods.
                if (!owner.nonPublic.TryGetValue(id, out var hidden)) continue;
                var type = IrType.Of(id);
                var target = new IrExpression.Narrow(source, type);
                var keys = Local("public", IrType.ArrayOf(IrType.String));
                List<IrStatement> list = [Set(keys, ArrayOf(IrType.String))];
                foreach (var (field, _) in owner.DataFields(id))
                {
                    if (hidden.Contains(field.Name)) continue;
                    var append = Do(new IrExpression.ArrayAppend(Get(keys), ArrayOf(IrType.String, Text(field.Name))));
                    list.Add(field.AssignedFlag != null ? IrCode.If(Defined(target, field), append) : append);
                }
                list.Add(Return(Fit(Get(keys), Any)));
                body.Add(IrCode.If(new IrExpression.HasType(source, type),
                    IrCode.If(new IrExpression.IsNull(key), [.. list]),
                    IrCode.If(And(Eq(mode, Num(1)), hidden.Select(n => Eq(name, Text(n))).Aggregate(Or)),
                        Return(new IrExpression.Null(Any)))));
            }
            body.Add(IrCode.If(new IrExpression.IsNull(key), Return(Fit(OwnKeys(source), Any))));
            body.Add(IrCode.If(Eq(mode, Num(1)), JsonMember(source, name)));
            // spec: TS-JSON-001(46). Only the replacement is subject
            // to omission and the check on bigint.
            body.Add(IrCode.If(Eq(mode, Num(2)),
                IrCode.If(Is(source, IrTypeOfKind.BigInt), owner.TypeError(Text("Cannot serialize BigInt"))),
                Return(Cond(Or(IsSymbol(source), Is(source, IrTypeOfKind.Function)), new IrExpression.Null(Any), source))));
            List<IrStatement> convert = [];
            if (owner.date is { } date)
                convert.Add(IrCode.If(new IrExpression.HasType(source, date), Return(DateJson(Time(new IrExpression.Narrow(source, date))))));
            foreach (var id in owner.DataClasses())
            {
                var type = IrType.Of(id);
                var holds = new IrExpression.HasType(source, type);
                var target = new IrExpression.Narrow(source, type);
                // A method's TypeScript visibility does not change the
                // conversion protocol. Only public data fields are inspected.
                if (owner.slots.TryGetValue(id, out var methods) && methods.FindIndex(m => m.Member == "toJSON") is >= 0 and var slot)
                {
                    var method = methods[slot];
                    if (method.Kind != Caldril.Hil.FunctionKind.Method || method.Parameters.Count > 1 || owner.Result(method) == IrType.Void)
                        throw new NotYetException("an unsupported JSON method");
                    convert.Add(IrCode.If(holds, Return(Fit(Invoke(method, target, method.Parameters.Count == 0 ? [] :
                        [new IrExpression.Narrow(key, IrType.String)], owner.virtualSlots[id][slot]), Any))));
                }
                foreach (var (field, index) in owner.DataFields(id))
                {
                    if (field.Name != "toJSON" || owner.NonPublic(id, field.Name) || field.Type.Kind != IrTypeKind.Function) continue;
                    var outer = body;
                    body = [];
                    var callback = FieldRead(target, index, field, "JSON.stringify");
                    if (callback.Type.IsNullable) body.Add(IrCode.If(new IrExpression.IsNull(callback), Return(source)));
                    var call = WithReceiver(target, Fit(callback, callback.Type.NonNull()), [name]);
                    convert.Add(IrCode.If(holds, [.. body, Return(BoxResult(call))]));
                    body = outer;
                }
            }
            // spec: TS-ARRAY-015(3). Match metadata is not part of
            // the JSON array. A missing capture gives a null element.
            if (owner.patterns.TryGetValue(true, out var matchId))
            {
                var type = IrType.Of(matchId);
                var match = new IrExpression.Narrow(source, type);
                var text = IrType.String.OrNull();
                var captures = Local("captures", IrType.ArrayOf(text));
                var i = Local("i", IrType.Number);
                var item = RegexCall("captured", text, match, Get(i));
                convert.Add(IrCode.If(new IrExpression.HasType(source, type),
                    Set(captures, ArrayOf(text)), Set(i, Num(0)),
                    While(Lt(Get(i), RegexCall("count", IrType.Number, match)),
                        Do(new IrExpression.ArrayAppend(Get(captures), ArrayOf(text, item))), Set(i, Add(Get(i), Num(1)))),
                    Return(Fit(Get(captures), Any))));
            }
            if (owner.indicesClass >= 0)
            {
                var type = IrType.Of(owner.indicesClass);
                convert.Add(IrCode.If(new IrExpression.HasType(source, type),
                    Return(Fit(IndexPairs(new IrExpression.Narrow(source, type)), Any))));
            }
            convert.Add(Return(source));
            body.AddRange(convert);
            return new IrFunction("<>parts", IrFunctionKind.Closure, env, 3, [.. locals], Any, [.. body]);
        }
    }
}
