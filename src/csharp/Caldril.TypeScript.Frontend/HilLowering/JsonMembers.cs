using Caldril.Backend.Ir;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-JSON-001(46). A named property need not be enumerable.
        // Read it from the holder after earlier conversions have run.
        private IrStatement[] JsonMember(IrExpression source, IrExpression key)
        {
            var missing = new IrExpression.Null(Any);
            var read = OpenProperty(KeyAction.Read, source, key, dataOnly: true);
            owner.KeySlot(KeyAction.Read, here, out var shape);
            List<IrStatement> steps = [IrCode.If(Supports(KeyAction.Read, source), Return(Lookup(KeyAction.Read, source, key))),
                IrCode.If(new IrExpression.HasType(source, shape), Return(read))];
            for (var i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (owner.ContainsParameter(type) || owner.TableOf(type) is not { IsWeak: false } map) continue;
                var target = new IrExpression.Narrow(source, type);
                IrExpression value = Cond(Eq(key, Text("size")), Fit(RuntimeLibrary.CollectionSize(map, target), Any), missing);
                if (map.IsMap && map.Key == IrType.String)
                    value = Cond(RuntimeLibrary.IsDictionary(target), read, value);
                steps.Add(IrCode.If(new IrExpression.HasType(source, type), Return(value)));
            }
            foreach (var (kind, type) in owner.byteTypes)
            {
                var target = new IrExpression.Narrow(source, type);
                List<IrStatement> fields = [];
                foreach (var name in new[] { "byteLength", "byteOffset", "length", "BYTES_PER_ELEMENT" })
                {
                    if (name == "byteOffset" && kind == ByteViewKind.ArrayBuffer ||
                        name is "length" or "BYTES_PER_ELEMENT" && !kind.IsTypedArray()) continue;
                    fields.Add(IrCode.If(Eq(key, Text(name)), Return(Fit(ByteMember(target, kind, name), Any))));
                }
                if (kind.IsTypedArray())
                {
                    var index = Local("index", IrType.Number);
                    fields.Add(Set(index, owner.library.ParseFloat(key, true)));
                    fields.Add(IrCode.If(Eq(NumberText(Get(index)), key), Return(read)));
                }
                steps.Add(IrCode.If(new IrExpression.HasType(source, type), [.. fields, Return(missing)]));
            }
            void Fields(int id, bool error)
            {
                var type = IrType.Of(id);
                var target = new IrExpression.Narrow(source, type);
                var fields = owner.classes[id].Fields;
                List<IrStatement> cases = [];
                for (var i = 0; i < fields.Length; i++)
                {
                    var field = fields[i];
                    if (field.Name == "pattern" || field.Name.StartsWith("<>", StringComparison.Ordinal)) continue;
                    cases.Add(IrCode.If(Eq(key, Text(field.Name)), Return(OwnField(target, i, field, "JSON.stringify"))));
                }
                if (error)
                    cases.Add(IrCode.If(Eq(key, Text("stack")), Return(Fit(StackText(target), Any))));
                steps.Add(IrCode.If(new IrExpression.HasType(source, type), [.. cases, Return(missing)]));
            }
            // spec: TS-ITERATION-007(14). Read the public pair, even when a frame extends it.
            if (owner.stepType is { } step) Fields(step.Index, false);
            if (owner.patterns.TryGetValue(false, out var regex)) Fields(regex, false);
            foreach (var id in owner.errors.Values.OrderDescending()) Fields(id, true);
            steps.Add(Return(missing));
            return [.. steps];
        }
    }
}
