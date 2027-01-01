using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-HIL-006(15). Describe an indexed store by parameter positions,
// never by the defining checker's symbols. Propagate the positions backwards
// through calls. Even mutually recursive wrappers have a finite set of triples.
internal sealed class ParameterWrites
{
    // Keep projections distinct from their source parameter. Flattening
    // `from[k]` to `from`, or treating ++ as the old selected value,
    // gives the wrong obligation when the caller chooses a literal slot.
    internal readonly record struct Input(int Parameter, int? Index = null, Kinds Computed = Kinds.None, Operand.Constant? Literal = null)
    {
        internal int Direct => Index == null ? Parameter : -1;
    }
    internal enum Selection { None, Callback, Element }
    // The object of a store that is no parameter: what a member or a variable around the function holds.
    internal const int Elsewhere = -2;
    internal readonly record struct Store(int Object, int Key, Input Value, Selection Selected = Selection.None,
        string? Member = null, SpreadItem? Spread = null, bool Nested = false);

    // spec: TS-PATTERN-012(14), CMP-HIL-006(15). Argument positions count
    // values, not expressions. After an open spread the next position is
    // a lower bound. Any value that can reach a selected slot must fit.
    internal readonly record struct SpreadItem(int? Position);
    internal readonly record struct Argument<T>(T Value, SpreadItem? Spread = null);

    internal static IEnumerable<Argument<T>> Expand<T>(T sequence, int? width)
    {
        if (width == null) yield return new(sequence, new SpreadItem(null));
        else for (var position = 0; position < width; position++)
            yield return new(sequence, new SpreadItem(position));
    }

    internal static IEnumerable<Argument<T>> Selected<T>(IEnumerable<Argument<T>> arguments, (int Start, int Count) range)
    {
        var next = 0;
        var open = false;
        foreach (var argument in arguments)
        {
            if (next - range.Start >= range.Count) yield break;
            if (argument.Spread is { Position: null }) open = true;
            else next++;
            if (open || next > range.Start) yield return argument;
        }
    }

    // Only a single known argument proves that a wrapper forwards the
    // same parameter. Keep holes for tuple items whose origin is unknown.
    internal static IEnumerable<T?> ByPosition<T>(IEnumerable<Argument<T>> arguments) where T : class
    {
        foreach (var argument in arguments)
        {
            if (argument.Spread is { Position: null }) yield break;
            yield return argument.Spread == null ? argument.Value : null;
        }
    }

    // The same argument positions mutate the receiver on either side
    // of a link. The start and delete count of splice are not elements.
    internal static (int Start, int Count)? Elements(string? name) => name switch
    {
        "push" or "unshift" => (0, int.MaxValue),
        "splice" => (2, int.MaxValue),
        "fill" => (0, 1),
        _ => null,
    };
    private readonly Dictionary<Variable, Operand> initializers = [];
    private readonly HashSet<Variable> otherUses = [];
    private readonly HashSet<Function> scanned = [];
    private readonly Dictionary<Function, HashSet<Store>> writes = [];
    private readonly Dictionary<Function, HashSet<int>> joins = [];
    private readonly Dictionary<Function, List<(Function Caller, Input[] Arguments)>> callers = [];

    internal Function? FunctionOf(Operand? value) => Resolve(value) is Operand.Code code ? code.Function : null;

    private Operand? Resolve(Operand? value)
    {
        HashSet<Variable>? seen = null;
        while (value is Operand.Named { Variable.Kind: VariableKind.Const } name)
        {
            if (!(seen ??= []).Add(name.Variable)) break;
            var owner = name.Variable.Owner;
            if (scanned.Add(owner))
                foreach (var op in Program.Walk(owner.Body))
                {
                    if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } variable, Operands: [var source] })
                        initializers.TryAdd(variable, source);
                    if (op.Kind != OpKind.Items)
                        foreach (var operand in op.Operands)
                            if (operand is Operand.Named { Variable.Kind: VariableKind.Const } seenName)
                                otherUses.Add(seenName.Variable);
                    foreach (var part in op.Parts)
                        if (part.Kind != PartKind.Spread && part.Value is Operand.Named { Variable.Kind: VariableKind.Const } entry)
                            otherUses.Add(entry.Variable);
                }
            if (!initializers.TryGetValue(name.Variable, out value)) break;
        }
        return value;
    }

    // spec: CMP-HIL-006(14). A join observes the elements supplied by
    // the caller. Follow the same parameter positions as an indexed write.
    internal IEnumerable<int> JoinedBy(Function root)
    {
        _ = Of(root);
        return joins.GetValueOrDefault(root) ?? [];
    }

    internal IEnumerable<Store> Of(Function root)
    {
        var pending = new Stack<Function>([root]);
        var updates = new Queue<(Function Function, Store Store)>();
        var observed = new Queue<(Function Function, int Parameter)>();
        while (pending.TryPop(out var function))
        {
            if (!writes.TryAdd(function, [])) continue;
            var projections = new Dictionary<int, Input>();
            var keys = new Dictionary<int, int>();
            var arrays = new Dictionary<int, IReadOnlyList<Part>>();
            var held = new HashSet<int>();
            int Position(Operand value) => Resolve(value) is Operand.Named name
                ? function.Parameters.IndexOf(name.Variable) : -1;
            int Index(Operand value) => value is Operand.Temp temp && keys.TryGetValue(temp.Id, out var key)
                ? key : Position(value);
            Input Describe(Operand value)
            {
                value = Resolve(value) ?? value;
                if (value is Operand.Constant literal) return new(-1, Literal: literal);
                if (value is not Operand.Temp temp) return new(Position(value));
                if (projections.TryGetValue(temp.Id, out var read)) return read;
                if (held.Contains(temp.Id)) return new(Elsewhere);
                return temp.Type.Kinds is Kinds.Number or Kinds.BigInt ? new(-1, Computed: temp.Type.Kinds) : new(-1);
            }

            int Destination(Operand value) => Position(value) is >= 0 and var position ? position
                : Resolve(value) is Operand.Temp temp && held.Contains(temp.Id) ||
                    Resolve(value) is Operand.Named { Variable: var outer } && outer.Owner != function && !IsDictionary(outer.Type)
                    ? Elsewhere : -1;

            // Keep the input parameter of each literal element. A snapshot
            // taken before the next argument has the very same elements.
            IReadOnlyList<Part>? Literal(Operand operand)
            {
                if (Resolve(operand) is not Operand.Temp temp || !arrays.TryGetValue(temp.Id, out var items)) return null;
                if (operand is Operand.Named { Variable: var variable } &&
                    (variable.Owner != function || variable.IsCaptured || otherUses.Contains(variable) ||
                        initializers.GetValueOrDefault(variable) is not Operand.Temp)) return null;
                return items;
            }

            IEnumerable<Argument<Operand>> Arguments(IReadOnlyList<Part> parts)
            {
                foreach (var part in parts)
                    if (part.Kind != PartKind.Spread) yield return new(part.Value);
                    else if (Literal(part.Value) is { } items)
                    {
                        foreach (var item in Arguments(items)) yield return item;
                    }
                    else foreach (var item in Expand(part.Value, part.Positions?.Count)) yield return item;
            }
            foreach (var op in Program.Walk(function.Body))
            {
                if (op is { Kind: OpKind.Read or OpKind.ReadAt or OpKind.ReadAccessor, Result: { } member } && !IsDictionary(member.Type) ||
                    op is { Kind: OpKind.View or OpKind.Narrow or OpKind.Claim, Operands: [Operand.Temp { Id: var from }], Result: { } } && held.Contains(from))
                    held.Add(op.Result!.Id);
                if (op is { Kind: OpKind.Array, Result: { } literal }) arrays[literal.Id] = op.Parts;
                if (op is { Kind: OpKind.Items, Operands: [var sequence], Result: { } snapshot })
                {
                    if (Literal(sequence) is { } items)
                        arrays[snapshot.Id] = items;
                    else projections[snapshot.Id] = Describe(sequence);
                }
                if (op is { Kind: OpKind.Key, Operands: [var key], Result: { } converted })
                    keys[converted.Id] = Position(key);
                if (op is { Kind: OpKind.ReadAt, Operands: [var source, var by], Result: { } read } &&
                    Index(by) is var selector && selector >= 0 && !function.Parameters[selector].Changes)
                    projections[read.Id] = new(Position(source), selector);
                // A named store has no key parameter. Preserve the member
                // when the receiver is forwarded by another function.
                if (op is { Kind: OpKind.Write, Name: { } named, Operands: [var instance, var assigned] })
                    Add(function, new(Position(instance), -1, Describe(assigned), Member: named));
                if (op is { Kind: OpKind.WriteAt, Operands: [var target, var index, var input] } &&
                    Destination(target) is var place && (place != Elsewhere || op.Detail != "apart"))
                    Add(function, new(place, Index(index), Describe(input)));
                foreach (var code in op.Uses.OfType<Operand.Code>()) Inside(function, code.Function, [function]);
                if (op.Kind != OpKind.Call) continue;
                if (op.Target is Target.Library { Name: "Array.join" or "ReadonlyArray.join" or "Array.toString" or "ReadonlyArray.toString" } &&
                    op.Operands is [var sequenceToJoin])
                    Join(function, Position(sequenceToJoin));
                if (op.Parts.Count == 0) continue;
                // A callback selected by a key consumes its own member's
                // value type. Keep that relation through forwarding calls.
                var invoked = op.Target is Target.Value callable ? callable.Held : op.Held;
                if (invoked != null && Describe(invoked).Index is { } selected)
                    foreach (var argument in Arguments(op.Parts))
                        Add(function, new(-1, selected, Describe(argument.Value), Selection.Callback, Spread: argument.Spread));
                if (op.Target is Target.Library { Name: var builtin } && builtin.StartsWith("Array.", StringComparison.Ordinal) &&
                    op.Operands is [var array] && Describe(array) is { Index: { } field } list && Elements(builtin[6..]) is { } range)
                    foreach (var argument in Selected(Arguments(op.Parts), range))
                    {
                        // A spread whose elements can have changed still
                        // writes a value of the selected list's item type.
                        var supplied = Describe(argument.Value);
                        var destination = argument.Spread != null && supplied.Parameter < 0 && supplied.Index == null
                            ? list.Parameter : -1;
                        Add(function, new(destination, field, supplied, Selection.Element, Spread: argument.Spread));
                    }
                switch (op.Target)
                {
                    case Target.One one: Call(one.Function); break;
                    case Target.OneOf group:
                        foreach (var method in group.Functions) Call(method);
                        break;
                    case Target.Value value when FunctionOf(value.Held) is { } code: Call(code); break;
                }

                void Call(Function callee)
                {
                    var args = ByPosition(Arguments(op.Parts)).Take(callee.Parameters.Count)
                        .Select(value => value != null ? Describe(value) : new Input(-1)).ToArray();
                    if (args.All(static arg => arg.Direct < 0)) return;
                    if (!callers.TryGetValue(callee, out var edges)) callers.Add(callee, edges = []);
                    edges.Add((function, args));
                    if (!writes.TryGetValue(callee, out var known)) pending.Push(callee);
                    else
                    {
                        foreach (var store in known.ToArray()) Forward(function, args, store);
                        if (joins.TryGetValue(callee, out var positions))
                            foreach (var position in positions.ToArray())
                                if (position < args.Length) Join(function, args[position].Direct);
                    }
                }
            }
        }
        while (updates.TryDequeue(out var update))
            if (callers.TryGetValue(update.Function, out var edges))
                foreach (var (caller, arguments) in edges)
                    Forward(caller, arguments, update.Store);
        while (observed.TryDequeue(out var join))
            if (callers.TryGetValue(join.Function, out var uses))
                foreach (var (caller, arguments) in uses)
                    if (join.Parameter < arguments.Length) Join(caller, arguments[join.Parameter].Direct);
        return writes[root];

        // Every member of a dictionary takes the same type, and none is readonly on its own.
        static bool IsDictionary(TypeRef type) =>
            type.Text.StartsWith("Record<string,", StringComparison.Ordinal) || type.Text.StartsWith("{ [", StringComparison.Ordinal);

        // A function made here can write to a parameter of this one, after the call too.
        void Inside(Function outer, Function inner, HashSet<Function> visited)
        {
            if (!visited.Add(inner)) return;
            var keys = new Dictionary<int, int>();
            int Position(Operand value) => value is Operand.Temp temp ? keys.GetValueOrDefault(temp.Id, -1)
                : Resolve(value) is Operand.Named name ? outer.Parameters.IndexOf(name.Variable) : -1;
            foreach (var op in Program.Walk(inner.Body))
            {
                if (op is { Kind: OpKind.Key, Operands: [var key], Result: { } converted }) keys[converted.Id] = Position(key);
                if (op is { Kind: OpKind.WriteAt, Operands: [var target, var index, var input] } && Position(target) is >= 0 and var position)
                    Add(outer, new(position, Position(index), new(Position(input)), Nested: true));
                foreach (var code in op.Uses.OfType<Operand.Code>()) Inside(outer, code.Function, visited);
            }
        }

        void Join(Function function, int position)
        {
            if (position < 0 || function.Parameters[position].Changes) return;
            if (!joins.TryGetValue(function, out var positions)) joins.Add(function, positions = []);
            if (positions.Add(position)) observed.Enqueue((function, position));
        }

        void Forward(Function caller, Input[] args, Store store)
        {
            Input At(int i) => i >= 0 && i < args.Length ? args[i] : new(-1);
            var input = store.Value;
            if (input.Computed == Kinds.None && input.Literal == null)
                input = input.Index is { } index
                    ? new(At(input.Parameter).Direct, At(index).Direct)
                    : At(input.Parameter);
            Add(caller, store with { Object = store.Object == Elsewhere ? Elsewhere : At(store.Object).Direct, Key = At(store.Key).Direct, Value = input });
        }

        void Add(Function function, Store store)
        {
            if ((store.Selected != Selection.None ? store.Key >= 0 && (store.Value.Direct >= 0 || store.Object >= 0) :
                store.Object >= 0 || store.Object == Elsewhere && store.Key >= 0) &&
                writes[function].Add(store)) updates.Enqueue((function, store));
        }
    }
}
