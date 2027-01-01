namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly record struct Local(Cell Cell, VariableKind Kind, bool Own = false);

    // A caller's variable need not have been read when the string is compiled.
    private Local? Resolve(Frame env, string name)
    {
        bool inEval = false;
        for (Frame? e = env; e != null; e = e.Parent)
        {
            inEval |= e.Evaluated;
            if (e.Added?.TryGetValue(name, out var added) == true) return new(added, VariableKind.Var);
            if (e.With != null) return null;
            if (!inEval && name != "arguments") continue;
            foreach (var (v, cell) in e.Cells)
                if (v.Written == name && e.Deletable?.ContainsValue(name) != true && !scriptMembers.ContainsKey(new Operand.Named(v))) return new(cell, v.Kind);
            if (e.Code == e.Parent?.Code) continue;
            if (e.Code.HasOwnName && e.Code.Called == name) return new(new(e.Functions[e.Code]), VariableKind.Const, true);
            if (name == "arguments" && e.Arguments != null && e.Code.Kind != FunctionKind.Arrow && !e.Evaluated)
                return new((e.Added ??= [])[name] = new(e.Arguments.Value), VariableKind.Var);
        }
        return null;
    }

    private object? ReadLocal(Local local, string name) => local.Cell.Value == Early
        ? throw Fail("Cannot access " + name + " before initialization", "ReferenceError") : local.Cell.Value;

    private object? AssignLocal(Frame env, Local local, string name, object? value)
    {
        ReadLocal(local, name);
        if (local.Own && !env.Code.IsStrict) return value;
        if (local.Kind is VariableKind.Const or VariableKind.Import) throw Fail("Assignment to constant variable");
        return local.Cell.Value = value;
    }

    private static Cell? Shadow(Frame env, Variable variable)
    {
        for (Frame? e = env; e != null && e.Code != variable.Owner; e = e.Parent)
            if (e.Added?.TryGetValue(variable.Written, out var added) == true) return added;
        return null;
    }

    // EvalDeclarationInstantiation checks all conflicts before creating any bindings.
    private void Instantiate(Module script, Frame frame, Frame? caller)
    {
        var owner = frame.Code.IsStrict ? frame : caller;
        while (owner != null && owner.Parent?.Code == owner.Code) owner = owner.Parent;
        if (owner != frame && owner?.Evaluated == true) owner = owner.VariableScope;
        if (owner != frame && owner?.Code.Kind == FunctionKind.Module && !owner.Evaluated && files[owner.Code.File].IsScript)
            owner = null;
        frame.VariableScope = owner;
        var members = script.Globals.Where(g => g.IsMember).ToList();
        foreach (var g in members)
        {
            if (owner?.TakingParameters == true &&
                (owner.Code.Parameters.Any(p => p.Written == g.Name) ||
                    owner.Code.Body.Take(owner.Code.ParameterSteps).Any(o => o.Kind == OpKind.Declare &&
                        o.Variable is { Kind: VariableKind.Parameter } p && p.Written == g.Name) || g.Name == "arguments" && owner.Code.Kind != FunctionKind.Arrow))
                throw Fail("Cannot redeclare " + g.Name, "SyntaxError");
            if (owner == null && lexical.ContainsKey(g.Name)) throw Fail("Cannot redeclare " + g.Name, "SyntaxError");
            if (owner == frame) continue;
            for (var e = caller; e != null; e = e.Parent)
            {
                if (e.Cells.Keys.Any(v => v.Written == g.Name && v.Kind is VariableKind.Let or VariableKind.Const))
                    throw Fail("Cannot redeclare " + g.Name, "SyntaxError");
                if (e == owner) break;
            }
            if (owner == null && (global.Own(g.Name) is null && !Extensible(global) ||
                g.Value is Operand.Code && global.Own(g.Name) is { Configurable: false } p &&
                (p.IsAccessor || !p.Writable || !p.Enumerable))) throw Fail("Cannot declare " + g.Name);
        }
        foreach (var g in members)
        {
            var fun = g.Value is Operand.Code c ? Closure(frame, c.Function) : null;
            if (owner == null)
            {
                var old = global.Own(g.Name);
                if (old == null || fun != null && old.Configurable) Data(global, g.Name, fun ?? U, A.Ordinary);
                else if (fun != null) Put(global, g.Name, fun);
                scriptMembers[g.Value] = g.Name;
                continue;
            }
            var slot = owner.Cells.FirstOrDefault(pair => pair.Key.Written == g.Name).Value;
            if (slot == null)
            {
                owner.Added ??= new(StringComparer.Ordinal);
                if (!owner.Added.TryGetValue(g.Name, out slot)) owner.Added[g.Name] = slot = new(U);
                // A closure made by eval looks the name up again after a successful delete.
                if (!frame.Code.IsStrict) (frame.Deletable ??= [])[g.Value] = g.Name;
            }
            if (g.Value is Operand.Named n) frame.Cells[n.Variable] = slot;
            if (g.Value is Operand.Code code) slot.Value = frame.Functions[code.Function] = fun!;
        }
        foreach (var op in Program.Walk(script.Start.Body).Where(step => step.Detail == "publish"))
        {
            var code = op.Function!;
            var name = code.Called!;
            bool conflict = false;
            for (var e = caller; e != null; e = e.Parent)
            {
                if (e.Cells.Keys.Any(v => v.Written == name && v.Kind is VariableKind.Let or VariableKind.Const)) conflict = true;
                if (e == owner) break;
            }
            if (conflict) continue;
            frame.Publish ??= [];
            if (owner == null)
            {
                if (lexical.ContainsKey(name)) continue;
                if (global.Own(name) == null)
                {
                    if (!Extensible(global)) continue;
                    Data(global, name, U, A.Ordinary);
                }
                frame.Publish[code] = value => Set(global, name, value, global);
            }
            else
            {
                var slot = owner.Cells.FirstOrDefault(pair => pair.Key.Written == name).Value;
                owner.Added ??= new(StringComparer.Ordinal);
                if (slot == null && !owner.Added.TryGetValue(name, out slot)) owner.Added[name] = slot = new(U);
                frame.Publish[code] = value => slot.Value = value;
            }
        }
    }
}
