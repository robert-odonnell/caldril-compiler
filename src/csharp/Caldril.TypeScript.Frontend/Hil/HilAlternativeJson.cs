using System.Text.Json;
using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static readonly TypeRef Items = new("unknown[]", Kinds.Array)
        { Shape = new(() => new Caldril.Shapes.Sequence(Caldril.Shapes.Ty.Unknown)) };

    // spec: CMP-HIL-006(34), TS-JSON-001(46). A literal without a reviver
    // supplies shape evidence. JSON.parse still runs at its original site.
    // Its dictionaries are the same string-keyed maps used by the runtime.
    private void ParsedLiteral(Op parse, string quoted)
    {
        if (quoted.Length > 65536) return;
        try
        {
            using var text = JsonDocument.Parse(quoted);
            if (text.RootElement is not { ValueKind: JsonValueKind.String } literal || literal.GetString() is not { } json) return;
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object)) return;
            var output = Temp(root.ValueKind == JsonValueKind.Array ? Items : Map);
            Dictionary<Op, Op[]> proposed = new()
            {
                [parse] = [new(OpKind.Call) { Target = parse.Target, Name = parse.Name, Relies = Relies.FixedGlobal,
                    Operands = parse.Operands, Parts = parse.Parts, At = parse.At, Result = output }],
            };
            Dictionary<Operand, Operand> numbers = [];
            HashSet<Op> arithmetic = [];
            if (!WalkValue(parse.Result!, output, root)) return;
            foreach (var operation in arithmetic)
            {
                if (operation.Operands is not [var a, var b] || NumberOf(a) is not { } left ||
                    NumberOf(b) is not { } right || operation.Result is not { } result) return;
                var number = Temp(Number);
                proposed.Add(operation, [new(OpKind.Binary) { Operands = [left, right], Name = operation.Name,
                    Detail = "number", Result = number, At = operation.At }]);
                if (!Observe(result, number, proposed)) return;
            }
            Commit(proposed);

            Operand? NumberOf(Operand value) => numbers.GetValueOrDefault(value) ??
                (value.TypeOf.Only(Kinds.Number) ? value : null);

            bool Numeric(Operand original, Operand actual)
            {
                if (uses.GetValueOrDefault(original) is [{ Kind: OpKind.Binary, Name: "+" or "-" or "*" or "/" or "%" } math])
                {
                    numbers.Add(original, actual);
                    arithmetic.Add(math);
                    return true;
                }
                return Observe(original, actual, proposed);
            }

            bool WalkValue(Operand original, Operand.Temp storage, JsonElement element)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if (element.ValueKind == JsonValueKind.Number) return Numeric(original, storage);
                if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null &&
                    uses.GetValueOrDefault(original) is [{ Kind: OpKind.Read, Result: { } result } read] && !uses.ContainsKey(result))
                {
                    var kind = element.ValueKind == JsonValueKind.Null ? "null" : "undefined";
                    proposed.Add(read, [.. ThrowTypeError("Cannot convert " + kind + " to object", read.At)]);
                    return true;
                }
                if (element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                    return Observe(original, storage, proposed);

                return AllUses(original, proposed, (_, use) =>
                {
                    if (use is { Kind: OpKind.Claim, Relies: Relies.ClaimHolds, Result: { } claim }
                        && Bans.Refusals(use, level).Any(b => b.Name == "`any` or `unknown` as an object"))
                    {
                        proposed.Add(use, []);
                        return WalkValue(claim, storage, element);
                    }
                    if (element.ValueKind == JsonValueKind.Array && use is { Kind: OpKind.ForEach, Name: "of" })
                        return TruthLoop(use, storage, proposed);
                    if (use.Result is not { } value || use.Held != null || use.Detail != null || use.Class != null) return false;
                    if (element.ValueKind == JsonValueKind.Array && use is { Kind: OpKind.Read, Name: "length" })
                    {
                        var length = Temp(Number);
                        proposed.Add(use, [new(OpKind.Read) { Name = "length", Operands = [storage], Result = length, At = use.At }]);
                        return Numeric(value, length);
                    }
                    JsonElement child;
                    Op next;
                    if (element.ValueKind == JsonValueKind.Object && use is { Kind: OpKind.Read, Name: { } key } && OwnName(key))
                    {
                        element.TryGetProperty(key, out child);
                        next = Call(storage, "get", Temp(TypeOfJson(child)), use.At, Key(key));
                    }
                    else if (element.ValueKind == JsonValueKind.Array && use is { Kind: OpKind.ReadAt, Operands: [_, var position] }
                        && Natural(position, out var index) && index < element.GetArrayLength())
                    {
                        child = element[index];
                        next = new(OpKind.ReadAt) { Operands = [storage, position], Result = Temp(TypeOfJson(child)), At = use.At };
                    }
                    else return false;
                    proposed.Add(use, [next]);
                    return WalkValue(value, next.Result!, child);
                });
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // Invalid or deeply nested JSON gives no evidence about a read, and neither does half a surrogate pair.
        }
    }

    private static TypeRef TypeOfJson(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Array => Items,
        JsonValueKind.Object => Map,
        JsonValueKind.Number => Number,
        JsonValueKind.String => TypeRef.Textual,
        JsonValueKind.True or JsonValueKind.False => TypeRef.Boolean,
        _ => Unknown,
    };

    // Use an explicit Boolean conversion on each original array element.
    // Never infer one element's kind from a different position.
    private bool TruthLoop(Op loop, Operand array, Dictionary<Op, Op[]> proposed)
    {
        if (loop.Item == null || uses.GetValueOrDefault(loop.Item) is not
            [{ Kind: OpKind.Store, Variable: { } item } store] || !Private(item) ||
            !declarations.TryGetValue(item, out var declaration) ||
            uses.GetValueOrDefault(new Operand.Named(item)) is not [{ Kind: OpKind.Truth } truth]) return false;
        var input = Temp(Unknown);
        proposed.Add(loop, [new(OpKind.ForEach) { Name = "of", Operands = [array], Relies = Relies.DeclaredMember,
            Item = input, Detail = loop.Detail, Regions = loop.Regions, At = loop.At }]);
        proposed.Add(declaration, []);
        proposed.Add(store, []);
        proposed.Add(truth, [Convert("Boolean", input, truth.Result!, truth.At)]);
        return true;
    }
}
