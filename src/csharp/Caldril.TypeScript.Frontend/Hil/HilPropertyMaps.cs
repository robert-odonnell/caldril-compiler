using System.Globalization;
using Caldril.Core;
using Caldril.Hil;
using Ty = Caldril.Shapes.Ty;

namespace Caldril.TypeScript.Frontend.Hil;

// spec: CMP-HIL-006(22). A private data object can use one ordered map for
// all its properties. Prove every use of every alias before changing any op.
internal sealed partial class HilAlternatives
{
    private static readonly TypeRef Map = new("Map<string, unknown>", Kinds.Object)
        { Shape = new(() => new HilShapes.Builtin("Map", [Ty.String, Ty.Unknown])) };
    private static readonly TypeRef Keys = new("MapIterator<string>", Kinds.Object)
        { Shape = new(() => new HilShapes.Builtin("MapIterator", [Ty.String])) };
    private static readonly TypeRef Properties = new("Record<string, unknown>", Kinds.Object)
        { Shape = new(() => new Caldril.Shapes.View([], Caldril.Shapes.Tail.Dictionary(Ty.Unknown, writable: true))) };

    private void PropertyMaps()
    {
        HashSet<Op> tried = [];
        foreach (var candidate in candidates)
        {
            var value = candidate;
            while (definitions.TryGetValue(value, out var definition) && tried.Add(definition))
            {
                if (definition.Kind == OpKind.Store) value = definition.Operands[0];
                else if (MapAlias(definition) || RestCopy(definition)) value = definition.Operands[0];
                else if (Assign(definition)) value = definition.Parts[0].Value;
                else if (Copy(definition)) value = definition.Parts.First(p => p.Kind == PartKind.Spread).Value;
                else
                {
                    if (Literal(definition))
                    {
                        try { TryObject(definition); }
                        catch (Caldril.Shapes.Pause) { /* Keep the original operations together. */ }
                    }
                    break;
                }
            }
        }
    }

    // spec: CMP-HIL-006(25). A cast or view on a closed plain object is
    // an alias, never a check that can justify the type of a later read.
    private bool DataAlias(Op op) =>
        op is { Kind: OpKind.View or OpKind.Claim, Operands: [_], Result.Type.Kinds: Kinds.Object,
            Relies: Relies.ViewHolds or Relies.ClaimHolds } && Bans.Refusals(op, level).Any(b =>
                b.Name is "one object, written as another type" or "writing where the source is readonly" or
                    "a view that can stop being true" or "an object said to be one that nothing tells" or
                "one object, two writable types" or "a required member as an optional one" or
                "an optional member the source does not mention" or "`any` or `unknown` as an object");

    // At levels 2 and 3 a wider writable view can be legal on its own.
    // When another use needs a map, follow the view and check its writes
    // too. The view alone does not trigger a change of representation.
    private bool MapAlias(Op op) => DataAlias(op) || level < 4 && op is
        { Kind: OpKind.View, Relies: Relies.ViewHolds, Operands: [_], Result.Type.Kinds: Kinds.Object,
            Detail: HilShapes.CanWrite or HilShapes.CanTakeAway };

    private static bool Copy(Op op) => op is { Kind: OpKind.Object, Relies: Relies.AllShown or Relies.None,
        Detail: null, IsOpen: false, Result: not null } && op.Parts.Count(p => p.Kind == PartKind.Spread) == 1 &&
        op.Parts.All(p => p.Kind == PartKind.Spread || p is
            { Kind: PartKind.Member, Name: not null and not "__proto__", Value: { } item } && item.TypeOf.Only(Kinds.Primitive));

    private static bool RestCopy(Op op) => op is { Kind: OpKind.Rest, Relies: Relies.AllShown or Relies.None,
        Detail: null, IsOpen: false, Result: not null, Operands: [_, ..] } &&
        op.Operands.Skip(1).All(key => key.TypeOf.Only(Kinds.String) && KnownKeys(key) != null);

    private static bool Assign(Op op) => op is
        { Kind: OpKind.Call, Target: Target.Library { Name: "Object.assign" }, Detail: null or "added field",
          Relies: Relies.FixedGlobal, Parts: [{ Kind: PartKind.Item }, { Kind: PartKind.Item }], Result: not null };

    private static bool Literal(Op op, bool computed = false, bool references = false) =>
        op is { Kind: OpKind.Object, Result: not null, Relies: Relies.None, Detail: null } &&
        op.Parts.All(p => p.Value.TypeOf.Only(references ? Kinds.Primitive | Kinds.Object | Kinds.Array : Kinds.Primitive) &&
            (p is { Kind: PartKind.Member, Name: not null and not "__proto__" } ||
             computed && p is { Kind: PartKind.Computed, Key.TypeOf.Kinds: Kinds.String }));

    private void TryObject(Op literal, Op? original = null, List<Op>? before = null, Operand? parameter = null)
    {
        Dictionary<Op, Op[]> proposed = [];
        Queue<(Operand Original, Operand Map)> pending = [];
        Dictionary<Operand, Operand> aliases = [];
        HashSet<Op> comparisons = [];
        var written = new Caldril.Shapes.ScalarWrites();
        var table = new Operand.Temp(literal.Result!.Id, Map);
        pending.Enqueue((parameter ?? literal.Result, table));
        List<(Op Use, Operand Map)> enumerations = [];
        (Op Exit, Operand Map)? returned = null;
        var retyped = false;
        List<(Op Read, string[]? Names)> reads = [];
        var mayHaveIndex = false;
        HashSet<string> deleted = new(StringComparer.Ordinal), excluded = new(StringComparer.Ordinal);
        var deletesAny = false;
        HashSet<string> added = new(StringComparer.Ordinal);
        var computedCopy = false;
        List<Op> create = before ?? [];
        create.Add(new(OpKind.New) { Target = new Target.Library("Map"), Result = table,
            Relies = Relies.FixedGlobal, At = literal.At });
        foreach (var part in literal.Parts) create.Add(Set(table, part.Name!, part.Value, literal.At));
        if (parameter == null) proposed.Add(original ?? literal, [.. create]);

        while (pending.TryDequeue(out var pair))
        {
            if (!aliases.TryAdd(pair.Original, pair.Map)) return;
            if (!uses.TryGetValue(pair.Original, out var readers)) continue;
            foreach (var op in readers)
            {
                CompilationBudget.Checkpoint();
                if (op is { Kind: OpKind.Same or OpKind.LooselySame, Operands: [_, _], IsOpen: false, Detail: null,
                        Relies: Relies.None or Relies.Converts, Held: null })
                {
                    comparisons.Add(op);
                    continue;
                }
                if (proposed.ContainsKey(op) || op.IsOpen || !Direct(op) ||
                    !MapAlias(op) && !Copy(op) && !RestCopy(op) && !DataEnumeration(op) &&
                    !keyLoops.Contains(op) && !keyReads.Contains(op) && !StaleRead(op) &&
                    Bans.Refusals(op, level).Any(b => b.Name is not ("`delete`" or "adding an undeclared field"))) return;
                // The fixed library method was saved solely for this call. Leaving
                // its load would turn it into a separate first-class method use.
                if (op.Held is { } held) proposed.Add(definitions[held], []);
                var map = pair.Map;
                var at = op.At;
                switch (op)
                {
                    case { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false, Changes: false } local,
                            Operands: [_], Detail: null } when !exposed.Contains(local) && declarations.TryGetValue(local, out var declaration) &&
                            !proposed.ContainsKey(declaration):
                        var replacement = new Variable(local.Name, VariableKind.Const, Map, function);
                        proposed.Add(declaration, [new(OpKind.Declare) { Variable = replacement, At = declaration.At }]);
                        proposed.Add(op, [new(OpKind.Store) { Variable = replacement, Operands = [map], At = at }]);
                        pending.Enqueue((new Operand.Named(local), new Operand.Named(replacement)));
                        break;
                    case { Kind: OpKind.Claim or OpKind.View } when MapAlias(op):
                        retyped = true;
                        proposed.Add(op, []);
                        pending.Enqueue((op.Result!, map));
                        break;
                    case { Kind: OpKind.Rest } when RestCopy(op) && op.Operands[0] == pair.Original:
                        // spec: CMP-HIL-006(47). The bindings have already
                        // read their fields. Remove keys only on the new copy.
                        var rest = new Operand.Temp(op.Result!.Id, Map);
                        List<Op> take = [new(OpKind.New) { Target = new Target.Library("Map"), Result = rest,
                            Parts = [new(PartKind.Item, null, map)], Relies = Relies.FixedGlobal, At = at }];
                        foreach (var removed in op.Operands.Skip(1))
                        {
                            excluded.UnionWith(KnownKeys(removed)!);
                            take.Add(Call(rest, "delete", Temp(TypeRef.Boolean), at, removed));
                        }
                        proposed.Add(op, [.. take]);
                        pending.Enqueue((op.Result, rest));
                        break;
                    case { Kind: OpKind.Object } when Copy(op) && op.Parts.Any(p => p.Kind == PartKind.Spread && p.Value == pair.Original):
                        // A hidden key may overwrite an earlier explicit field
                        // with a value outside the field's declared type.
                        retyped |= op.Parts.Count > 1;
                        var copy = new Operand.Temp(op.Result!.Id, Map);
                        List<Op> build = [new(OpKind.New) { Target = new Target.Library("Map"), Result = copy,
                            Parts = op.Parts[0].Kind == PartKind.Spread ? [new(PartKind.Item, null, map)] : [],
                            Relies = Relies.FixedGlobal, At = at }];
                        foreach (var part in op.Parts)
                            if (part.Kind == PartKind.Member) build.Add(Set(copy, part.Name!, part.Value, at));
                            else if (op.Parts[0].Kind != PartKind.Spread) CopyEntries(map, copy, at, build);
                        proposed.Add(op, [.. build]);
                        pending.Enqueue((op.Result, copy));
                        break;
                    case { Kind: OpKind.Call } when Assign(op) && op.Parts[0].Value == pair.Original &&
                        op.Parts[1].Value is Operand.Temp source && uses[source].Count == 1 &&
                        definitions.TryGetValue(source, out var from) && Literal(from, computed: true) &&
                        from.Parts.Any(p => p.Kind == PartKind.Member) &&
                        ShapeArms(op.Parts[0].Value.TypeOf) is [Caldril.Shapes.View destination] &&
                        !destination.Ordered.Any(m => m.Readonly):
                        // The source is a fresh literal. Its values are already evaluated, in order.
                        proposed.Add(from, []);
                        List<Op> sets = [];
                        var alias = new Operand.Temp(op.Result!.Id, Map);
                        Op? saved = null;
                        foreach (var part in from.Parts)
                        {
                            if (part.Key is { } keyToCopy)
                            {
                                computedCopy = retyped = true;
                                sets.AddRange(SetAt(map, keyToCopy, part.Value, at));
                                continue;
                            }
                            if (!added.Add(part.Name!) || destination.Ordered.Any(m => m.Key.Name == part.Name)) return;
                            saved = Set(map, part.Name!, part.Value, at);
                            sets.Add(saved);
                        }
                        // Map.set returns its receiver, including when later
                        // computed fields overwrite a key of the same kind.
                        saved!.Result = alias;
                        proposed.Add(op, [.. sets]);
                        pending.Enqueue((op.Result, alias));
                        break;
                    case { Kind: OpKind.Read, Name: { } read, Detail: null or HilBuilder.OrAbsent, Class: null }
                        when OwnName(read) && (op.Relies is Relies.None or Relies.PlainMember || StaleRead(op)):
                        retyped |= StaleRead(op);
                        reads.Add((op, [read]));
                        proposed.Add(op, [Get(map, Key(read), op)]);
                        break;
                    case { Kind: OpKind.ReadAt, Operands: [_, var index], Detail: null or HilBuilder.OrAbsent }
                        when keyReads.Contains(op) || op.Relies == Relies.PlainMember &&
                            guardedReads.Contains(op) && index.TypeOf.Only(Kinds.String):
                        reads.Add((op, null));
                        proposed.Add(op, [Get(map, index, op)]);
                        break;
                    case { Kind: OpKind.ReadAt, Operands: [_, var index], Detail: null or HilBuilder.OrAbsent, Relies: Relies.None or Relies.PlainMember }
                        when KnownKeys(index) is { } names && names.All(OwnName):
                        reads.Add((op, names));
                        proposed.Add(op, [Get(map, index, op)]);
                        break;
                    case { Kind: OpKind.Write, Name: { } write, Detail: null, Operands: [_, var item], Relies: Relies.PlainMember }
                        when write != "__proto__" && item.TypeOf.Only(Kinds.Primitive):
                        proposed.Add(op, [Set(map, write, item, at)]);
                        break;
                    case { Kind: OpKind.WriteAt, Operands: [_, var index, var item], Detail: null, Relies: Relies.PlainMember }
                        when index.TypeOf.Only(Kinds.String) && item.TypeOf.Only(Kinds.Primitive):
                        if (item.TypeOf.May(Kinds.Null)) return;
                        proposed.Add(op, SetAt(map, index, item, at));
                        break;
                    case { Kind: OpKind.Delete, Detail: null, Relies: Relies.None }:
                        var key = op.Name is { } name ? Key(name) : op.Operands[1];
                        if (!key.TypeOf.Only(Kinds.String)) return;
                        if (KnownKeys(key) is { } keysDeleted) deleted.UnionWith(keysDeleted);
                        else deletesAny = true;
                        // Deleting an absent property succeeds too.
                        proposed.Add(op, [Call(map, "delete", new(++next, TypeRef.Boolean), at, key),
                            new(OpKind.Unary) { Name = "!", Operands = [new Operand.Constant("false", Kinds.Boolean)], Result = op.Result, At = at }]);
                        break;
                    case { Kind: OpKind.Has, Operands: [var member, _], Class: null }
                        when KnownKeys(member) is { } names && names.All(OwnName):
                        proposed.Add(op, [Call(map, "has", op.Result!, at, member)]);
                        break;
                    case { Kind: OpKind.Call, Target: Target.Library { Name: "Object.hasOwn" },
                            Parts: [{ Kind: PartKind.Item } target, { Kind: PartKind.Item } property] }
                        when target.Value == pair.Original && property.Value.TypeOf.Only(Kinds.String):
                        proposed.Add(op, [Call(map, "has", op.Result!, at, property.Value)]);
                        break;
                    case { Kind: OpKind.ForEach } when keyLoops.Contains(op):
                    case { Kind: OpKind.Call, Target: Target.Library { Name: "Object.keys" }, Parts: [{ Kind: PartKind.Item }] }:
                    case { Kind: OpKind.Call } when DataEnumeration(op) && op.Parts[0].Value == pair.Original:
                        // Another alias may add an index. Choose the snapshot
                        // only after seeing every possible write to the object.
                        enumerations.Add((op, map));
                        break;
                    case { Kind: OpKind.Return, Operands: [var value], Detail: null, Relies: Relies.None }
                        when returned == null && !function.IsAsync && value == pair.Original &&
                            function.Body.LastOrDefault() == op:
                        // No finally or subsequent code may observe a different
                        // identity. Check the returned shape after all aliases.
                        returned = (op, map);
                        break;
                    default: return;
                }
            }
        }
        foreach (var compare in comparisons)
        {
            if (!aliases.TryGetValue(compare.Operands[0], out var left) ||
                !aliases.TryGetValue(compare.Operands[1], out var right)) return;
            proposed.Add(compare, [new(OpKind.Same) { Name = compare.Kind == OpKind.Same ? compare.Name : compare.Name + "=",
                Operands = [left, right], Result = compare.Result, At = compare.At }]);
        }
        if (retyped || deletesAny || deleted.Count != 0)
        {
            foreach (var (read, names) in reads)
            {
                // A guarded read still has its key. An unguarded read
                // after a possible deletion must allow the actual absence.
                var missing = names != null && (deletesAny || deleted.Overlaps(names));
                if (!retyped && (!missing || read.Detail != null || read.Result!.Type.May(Kinds.Undefined))) continue;
                if (!missing && read.Result!.Type.Only(Kinds.Primitive) &&
                    read.Result.Type.Shape?.Value is { } expected &&
                    (names == null ? FitsValue(written.ValuesFor(expected), expected) :
                        !excluded.Overlaps(names) && names.All(name => literal.Parts.Any(p => p.Name == name) &&
                            FitsValue(written.At(name, expected), expected)))) continue;
                var raw = Temp(Unknown);
                if (!Observe(read.Result!, raw, proposed)) return;
                proposed[read][0].Result = raw;
            }
        }
        if (computedCopy && !new[] { Ty.Number, Ty.Boolean, Ty.String, Ty.BigInt }
            .Any(kind => FitsValue(written.Values, kind))) return;
        foreach (var (use, map) in enumerations)
        {
            if (DataEnumeration(use) && (ValueSlot(use) is not { } place || !FitsValue(written.ValuesFor(place), place))) return;
            EnumerateProperties(proposed, use, map, mayHaveIndex);
        }
        if (returned is { } output)
        {
            // spec: CMP-HIL-006(22,47). Only a fresh ordinary object can
            // leave this scope. Every required key must survive every edit.
            if (deleted.Count == 0 && !deletesAny ||
                ShapeArms(function.Result) is not [Caldril.Shapes.View { ClassName: null } view] ||
                view.Facts.Exclusions.Count != 0) return;
            var dictionary = view.Tail.Kind == Caldril.Shapes.TailKind.Dictionary;
            if (dictionary)
            {
                if (view.Ordered.Length != 0 || !FitsValue(written.ValuesFor(view.Tail.Value!), view.Tail.Value!)) return;
            }
            else
            {
                if (view.Tail.Kind is not (Caldril.Shapes.TailKind.Open or Caldril.Shapes.TailKind.Exact)) return;
                // Project every key the destination can name. Uncertain writes
                // can change any such value, but cannot guarantee its presence.
                List<Caldril.Shapes.Member> fields = [];
                foreach (var field in view.Ordered)
                {
                    var key = field.Key.Name;
                    if (field.Kind != Caldril.Shapes.MemberKind.Data || field.Key.Kind != Caldril.Shapes.KeyKind.Text ||
                        !OwnName(key)) return;
                    var values = written.At(key, field.Type);
                    if (values == Ty.Never) continue;
                    var optional = deletesAny || deleted.Contains(key) || excluded.Contains(key) ||
                        !literal.Parts.Any(part => part.Name == key);
                    fields.Add(new(key, values, optional));
                }
                var row = new Caldril.Shapes.View(fields, Caldril.Shapes.Tail.Exact);
                if (!Proven(Evidence.Initializes(row, Visible(view)))) return;
            }
            var at = output.Exit.At;
            var record = Temp(function.Result);
            var entries = dictionary ? record : Temp(Properties);
            List<Op> publish = [ObjectCall("fromEntries", output.Map, entries, at)];
            if (!dictionary) publish.Add(new(OpKind.Object)
                { Parts = [new(PartKind.Spread, null, entries)], Result = record, At = at });
            publish.Add(new(OpKind.Return) { Operands = [record], At = at });
            proposed.Add(output.Exit, [.. publish]);
        }
        if (parameter != null)
        {
            // Initialize once, on the first use. A conditional first
            // use could leave the table undefined on another path.
            var first = Program.Walk(function.Body).First(uses[parameter].Contains);
            if (!function.Body.Contains(first) || !proposed.TryGetValue(first, out var steps)) return;
            proposed[first] = [.. create, .. steps];
        }
        Commit(proposed);

        Op Set(Operand map, string key, Operand item, Place at)
        {
            written.Include(key, HilShapes.StoredType(item));
            mayHaveIndex |= IsIndex(key);
            return Call(map, "set", new(++next, Map), at, Key(key), item);
        }

        Op[] SetAt(Operand map, Operand index, Operand item, Place at)
        {
            var store = Call(map, "set", new(++next, Map), at, index, item);
            var possible = KnownKeys(index);
            var value = HilShapes.StoredType(item);
            if (possible == null) written.IncludeUnknownKey(value);
            else foreach (var key in possible) written.Include(key, value);
            if (possible == null || possible.Any(IsIndex)) mayHaveIndex = true;
            if (possible != null && !possible.Contains("__proto__", StringComparer.Ordinal)) return [store];
            // The inherited setter ignores primitive values other than null.
            var normal = new Operand.Temp(++next, TypeRef.Boolean);
            return [new(OpKind.Same) { Name = "!==", Operands = [index, Key("__proto__")], Result = normal, At = at },
                new(OpKind.If) { Operands = [normal], Regions = [new("then", [store])], At = at }];
        }
    }

    // spec: CMP-HIL-006(22,43). A map preserves insertion order. If a key
    // could be an array index, let the dictionary's own-key operation put
    // indices first. Subsequent membership tests still use the live map.
    private void EnumerateProperties(Dictionary<Op, Op[]> proposed, Op use, Operand map, bool mayHaveIndex)
    {
        var at = use.At;
        var snapshot = use.Result ?? Temp(Strings);
        List<Op> steps = [];
        if (mayHaveIndex || DataEnumeration(use))
        {
            var dictionary = Temp(Properties);
            steps.Add(ObjectCall("fromEntries", map, dictionary, at));
            steps.Add(ObjectCall(EnumerationName(use), dictionary, snapshot, at));
        }
        else
        {
            var keys = Temp(Keys);
            steps.Add(Call(map, "keys", keys, at));
            steps.Add(new(OpKind.Call)
            {
                Name = "from", Target = new Target.Library("Array.from"), Operands = [new Operand.Outside("Array")],
                Parts = [new(PartKind.Item, null, keys)], Result = snapshot, Relies = Relies.FixedGlobal, At = at,
            });
        }
        if (use.Kind == OpKind.ForEach)
        {
            steps.Add(EachKey(use, snapshot));
            GuardTurn(proposed, use, Call(map, "has", Temp(TypeRef.Boolean), at, use.Item!));
        }
        proposed.Add(use, [.. steps]);
    }

    private static Op ObjectCall(string name, Operand value, Operand.Temp result, Place at) => new(OpKind.Call)
    {
        Name = name, Target = new Target.Library("Object." + name), Operands = [new Operand.Outside("Object")],
        Parts = [new(PartKind.Item, null, value)], Result = result, Relies = Relies.FixedGlobal, At = at,
    };

    private static bool StaleRead(Op op) => op is { Kind: OpKind.Read, From: not null,
        Relies: Relies.PlainMember | Relies.Unchanged, Detail: null, Held: null, Class: null };

    // spec: CMP-HIL-006(47). Members before a spread establish their key
    // positions. Overwriting one during the copy preserves that position.
    private void CopyEntries(Operand source, Operand destination, Place at, List<Op> steps)
    {
        var keys = Temp(Keys);
        var name = Temp(TypeRef.Textual);
        var value = Temp(Unknown);
        steps.Add(Call(source, "keys", keys, at));
        steps.Add(new(OpKind.ForEach)
        {
            Name = "of", Item = name, Detail = "<>copy" + name.Id, Operands = [keys], At = at,
            Relies = Relies.DeclaredMember, Regions = [new("body", [
                Call(source, "get", value, at, name), Call(destination, "set", Temp(Map), at, name, value)])],
        });
    }

    // A library method may have been saved before evaluating its arguments.
    private bool Direct(Op op) => op.Held == null || op.Held is Operand.Temp &&
        op.Target is Target.Library library && uses[op.Held].Count == 1 &&
        definitions.GetValueOrDefault(op.Held) is { Kind: OpKind.Global, Name: { } name, Relies: Relies.FixedGlobal } &&
        name == library.Name;

    private static bool IsIndex(string key) => uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    // A computed key may stand for a finite union of string literals.
    private static string[]? KnownKeys(Operand key)
    {
        if (key is Operand.Constant { Kinds: Kinds.String } text && !text.Text.Contains('\\'))
            return [text.Text[1..^1]];
        if (ShapeArms(key.TypeOf) is not { } arms) return null;
        List<string> names = [];
        foreach (var arm in arms)
            if (arm is Caldril.Shapes.Atom { Literal: string name }) names.Add(name);
            else return null;
        return names.Count == 0 ? null : [.. names];
    }

    private static Operand.Constant Key(string name) => new(HilBuilder.Quoted(name), Kinds.String);

    private static bool OwnName(string key) => key is not ("constructor" or "toString" or "valueOf" or "toLocaleString" or
        "isPrototypeOf" or "hasOwnProperty" or "propertyIsEnumerable" or "__proto__" or "__defineGetter__" or
        "__defineSetter__" or "__lookupGetter__" or "__lookupSetter__");

    // spec: CMP-HIL-005(4,7). A fallback must see the missing key before
    // the number, string or other declared value is required.
    private static Op Get(Operand map, Operand key, Op read)
    {
        var get = Call(map, "get", read.Result!, read.At, key);
        get.Detail = read.Detail;
        return get;
    }

    private static Op Call(Operand map, string name, Operand.Temp result, Place at, params Operand[] args) =>
        new(OpKind.Call) { Name = name, Target = new Target.Library("Map." + name), Operands = [map],
            Parts = [.. args.Select(value => new Part(PartKind.Item, null, value))], Result = result, Relies = Relies.DeclaredMember, At = at };
}
