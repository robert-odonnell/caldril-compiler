namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void Cloning()
    {
        prototypes["DataCloneError"] = Create("Error");
        Data(prototypes["DataCloneError"], "name", "DataCloneError");
        Fn(global, "structuredClone", 1, (_, a) =>
        {
            if (a.Length == 0) throw Fail("Expected a value");
            var transfer = Absent(Arg(a, 1)) ? U : Get(Require(a[1]), "transfer");
            HashSet<Obj> move = [];
            if (transfer != U)
                foreach (var entry in Values(Require(transfer)))
                {
                    var buffer = Require(entry);
                    if (!buffers.TryGetValue(buffer, out var b) || b.Shared || b.Detached || b.Immutable || !move.Add(buffer)) throw Invalid();
                }
            Dictionary<Obj, Obj> seen = [];
            var result = Clone(a[0]);
            foreach (var buffer in move)
            {
                if (buffers[buffer].Detached) throw Invalid();
                buffers[buffer].Detach();
            }
            return result;

            Thrown Invalid() => Fail("Value cannot be cloned", "DataCloneError");
            object? Clone(object? value)
            {
                Tick();
                if (value is Symbol || Callable(value)) throw Invalid();
                if (value is not Obj o) return value;
                if (seen.TryGetValue(o, out var old)) return old;
                if (proxies.ContainsKey(o) || promises.ContainsKey(o) || uncloneable.ContainsKey(o) ||
                    argumentObjects.ContainsKey(o) || namespaces.ContainsValue(o)) throw Invalid();
                Enter();
                try
                {
                    if (boxes.TryGetValue(o, out var box)) return seen[o] = box is Symbol ? throw Invalid() : Box(box);
                    if (dateValues.TryGetValue(o, out double time))
                    {
                        var date = seen[o] = Create("Date");
                        dateValues[date] = time;
                        return date;
                    }
                    if (patterns.TryGetValue(o, out var code)) return seen[o] = PatternObject(code.Source, code.Flags);
                    if (buffers.TryGetValue(o, out var bytes))
                    {
                        if (bytes.Shared) return seen[o] = SharedBuffer(bytes);
                        if (bytes.Detached) throw Invalid();
                        var buffer = seen[o] = Buffer(bytes.Length, bytes.Maximum);
                        bytes.Bytes.CopyTo(buffers[buffer].Writable);
                        if (bytes.Immutable) buffers[buffer].MakeImmutable();
                        return buffer;
                    }
                    if (views.TryGetValue(o, out var v))
                    {
                        if (v.Outside) throw Invalid();
                        var buffer = Require(Clone(v.Buffer));
                        var clonedView = seen[o] = Create(v.Data ? v.Kind : v.Kind + "Array");
                        views[clonedView] = v with { Buffer = buffer, Block = buffers[buffer] };
                        return clonedView;
                    }
                    if (collections.TryGetValue(o, out var table))
                    {
                        if (table.Kind is not ("Map" or "Set")) throw Invalid();
                        var target = seen[o] = Create(table.Kind);
                        List<Entry?> entries = [];
                        collections[target] = (table.Kind, entries);
                        foreach (var entry in table.Items.ToArray())
                            if (entry != null) entries.Add(new(Clone(entry.Key), Clone(entry.Value)));
                        return target;
                    }
                    if (errors.ContainsKey(o))
                    {
                        var name = Get(o, "name") as string;
                        var error = seen[o] = Error(name is "EvalError" or "RangeError" or "ReferenceError" or "SyntaxError"
                            or "TypeError" or "URIError" ? name : "Error", o.Own("message") is { IsAccessor: false } msg ? Str(msg.Value) : null);
                        if (o.Own("cause") is { IsAccessor: false } cause) Data(error, "cause", Clone(cause.Value));
                        return error;
                    }
                    var copy = seen[o] = Create(o.IsArray ? "Array" : "Object");
                    if (o.IsArray) Put(copy, "length", (double)o.Length);
                    foreach (var key in o.OwnKeys())
                        if (key.Kind == Caldril.Shapes.KeyKind.Text && o.Own(key)?.Enumerable == true)
                            Data(copy, key, Clone(Get(o, key)), A.Ordinary);
                    return copy;
                }
                finally { depth--; }
            }
        });
    }
}
