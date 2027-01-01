using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASS-030(1), TS-TOKEN-006(11)
    // Evaluate a class key once. A symbol is compared by identity, even
    // when two descriptions agree. Its text is never an enumerable key.
    private readonly Dictionary<Operand.MemberKey, int> keyStorage = [];
    private readonly Dictionary<IrField, Operand.MemberKey> computedFields = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IrField> symbolFields = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IrField> hiddenFields = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, Dictionary<int, int>> literalKeys = [];

    private int KeyStorage(Operand.MemberKey key)
    {
        if (keyStorage.TryGetValue(key, out var known)) return known;
        var index = fields.Count;
        fields.Add(new("<>key" + index, Any));
        return keyStorage[key] = index;
    }

    // spec: TS-TOKEN-006(11), TS-PATTERN-004(4). A public key can
    // contain the same text as a private field or a symbol slot.
    // Only the field chosen by the layout has the internal role.
    private bool TextField(int id, int slot, IrField field)
    {
        if (classes[id].IsLiteral)
            return !literalKeys.TryGetValue(id, out var keys) || !keys.ContainsKey(slot) && !keys.ContainsValue(slot);
        return !hiddenFields.Contains(field) && !computedFields.ContainsKey(field) && !symbolFields.Contains(field);
    }

    // A string starting with [ or # is an explicit key in the HIL.
    // A constant still gives the layout its actual enumerable name.
    private Dictionary<Operand.MemberKey, string>? constantKeys;

    private string? ConstantKey(Operand.MemberKey key)
    {
        if (constantKeys == null)
        {
            constantKeys = [];
            foreach (var (_, op) in AllOps)
            {
                if (op.Kind != OpKind.Class || op.Class is not { } c) continue;
                var skip = c.Base == null ? 0 : 1;
                for (var i = skip; i < op.Operands.Count; ++i)
                    if (op.Operands[i] is Operand.Constant { Kinds: Kinds.String } text)
                        constantKeys[new(c, i - skip + 1)] = Hil.HilBuilder.Unescaped(text.Text);
            }
        }
        return constantKeys.GetValueOrDefault(key);
    }

    private string ComputedName(Operand.MemberKey key) => ConstantKey(key) ?? HiddenName(key.Class.Name + ".#key" + key.Place);

    private sealed partial class FunctionLowering
    {
        private IrExpression.GetField SavedKey(Operand.MemberKey key) =>
            new(State, owner.KeyStorage(key), Any);

        private void ClassKeys(Op op, Class c)
        {
            var number = 0;
            foreach (var operand in op.Operands.Skip(c.Base is null ? 0 : 1))
            {
                var key = PropertyKey(Value(operand));
                body.Add(new IrStatement.SetField(State, owner.KeyStorage(new(c, ++number)), Fit(key, Any)));
            }
        }

        private IrExpression PropertyKey(IrExpression value) => value.Type == owner.symbol ? value :
            value.Type.Kind == IrTypeKind.Object ? Cond(IsSymbol(value), Fit(value, Any), Fit(TextOf(value), Any)) : TextOf(value);

        private IrExpression KeyName(string name) =>
            name.StartsWith("[Symbol.", StringComparison.Ordinal) && name.EndsWith(']') ? WellKnown(name[1..^1]) : Text(name);

        private IrExpression? FieldKey(IrExpression target, int slot, IrField field)
        {
            var id = target.Type.Index;
            if (owner.literalKeys.TryGetValue(id, out var keys))
            {
                if (keys.TryGetValue(slot, out var key)) return new IrExpression.GetField(target, key, owner.SymbolType());
                if (keys.ContainsValue(slot)) return null;
            }
            if (owner.classes[id].IsLiteral) return Text(field.Name);
            if (owner.computedFields.TryGetValue(field, out var computed)) return SavedKey(computed);
            if (owner.hiddenFields.Contains(field)) return null;
            return owner.symbolFields.Contains(field) ? KeyName(field.Name) : Text(field.Name);
        }

        private bool IsSymbolPart(Part part) => part.Key is not null && Value(part.Key).Type == owner.symbol ||
            part.Name?.StartsWith("[Symbol.", StringComparison.Ordinal) == true;

        private void SymbolPart(Part part, Queue<(string Key, string Value)> slots, Action<string, IrExpression> put)
        {
            if (!slots.TryDequeue(out var slot)) throw new NotYetException("a symbol missing from its literal layout");
            put(slot.Key, part.Key is null ? KeyName(part.Name!) : Value(part.Key));
            if (part is { Kind: PartKind.Method, Value: Operand.Code code })
            {
                Make(code.Function);
                put(slot.Value, Closure(code.Function));
            }
            else if (part.Kind is PartKind.Member or PartKind.Computed) put(slot.Value, Value(part.Value));
            else throw new NotYetException("a symbol accessor");
        }
    }
}
