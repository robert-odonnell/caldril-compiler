namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private object? Global(Frame env, string name, bool optional = false, bool resolved = false)
    {
        if (!resolved && Resolve(env, name) is { } local) return ReadLocal(local, name);
        if (!resolved && NameOwner(env, name) is { } obj) return ReadBinding(env, obj, name);
        if (lexical.TryGetValue(name, out var binding)) return Value(binding.Frame, binding.Value);
        switch (name)
        {
            case "arguments" when env.Arguments != null: return env.Arguments.Value;
            case "what was thrown": return env.Caught;
            case "new.target": return env.Target;
            case "import.meta": return Meta(env);
        }
        int dot = name.IndexOf('.');
        if (dot >= 0)
        {
            object? result = Global(env, name[..dot]);
            foreach (string part in name[(dot + 1)..].Split('.')) result = Get(result, part);
            return result;
        }
        if (Has(global, name)) return Get(global, name);
        if (optional) return U;
        throw Fail(name + " is not defined", "ReferenceError");
    }

    private object? Value(Frame env, Operand operand) => operand switch
    {
        Operand.Temp t => env.Temps[t.Id],
        Operand.Constant c => Constant(c),
        Operand.Named n => Load(env, n.Variable),
        Operand.Whole w when scriptMembers.TryGetValue(w, out var name) => Get(global, name),
        Operand.Whole w => w.IsNames ? Namespace(w.Space.File) : Whole(w.Space),
        Operand.Made m => ClassOf(env, m.Class).Constructor,
        Operand.Outside o when o == Operand.Exports => modules[env.Code.File].This,
        Operand.Outside o when o == Operand.Globals && env.Statement != null =>
            env.This == Early ? throw Fail("Uninitialized this", "ReferenceError") : env.This,
        Operand.Outside o when o == Operand.Globals || o.Name == "names" => global,
        Operand.MemberKey key => KeyValue(ClassOf(env, key.Class).Keys[key.Place]),
        Operand.Outside o => Global(env, o.Name),
        Operand.Code c => Code(env, c.Function),
        _ => throw new Stop("Not run: " + operand)
    };

    private object? Callee(Frame env, Op op, object? receiver)
    {
        if (op.Name != null && op.Operands.Count != 0) return ReadMember(env, op, receiver, op.Name);
        return op.Target switch
        {
            Target.OneOf group when op.Kind == OpKind.New => ClassOf(env, scriptClasses.TryGetValue((env.Code.File, group.Method), out var cls) ? cls : namedClasses[group.Method]).Constructor,
            Target.One one => Code(env, one.Function),
            Target.Library lib => Global(env, lib.Name),
            Target.Value v => Value(env, v.Held),
            _ => throw new Stop("Not run: " + Printer.Print(op))
        };
    }

    private IEnumerable<object?> Parts(Frame env, IReadOnlyList<Part> parts)
    {
        foreach (var part in parts)
        {
            var x = Value(env, part.Value);
            if (part.Kind == PartKind.Spread)
                foreach (var item in (x is Spread s ? s.Values : Values(x))) yield return item;
            else yield return x;
        }
    }

    private Obj Literal(Frame env, Op op)
    {
        var o = Create(op.Kind == OpKind.Array ? "Array" : "Object");
        foreach (var p in op.Parts)
        {
            if (p.Kind == PartKind.Hole) { Put(o, "length", o.Length + 1d); continue; }
            if (p.Kind == PartKind.Spread)
            {
                var source = Value(env, p.Value);
                if (o.IsArray) foreach (var x in (source is Spread s ? s.Values : Values(source))) Append(o, x);
                else Copy(o, source);
                continue;
            }
            if (o.IsArray) { Append(o, Value(env, p.Value)); continue; }
            if (p.Kind == PartKind.Prototype)
            {
                var parent = Value(env, p.Value);
                // A prototype setter does not perform NamedEvaluation.
                if (p.Value is Operand.Code { Function: { HasOwnName: false, IsDeclared: false } } && parent is Obj fn)
                {
                    Data(fn, "name", "", A.Configurable);
                    functionNames[fn] = "";
                }
                if (parent is null or Obj) o.SetPrototype(parent as Obj);
                continue;
            }
            var key = p.Key == null ? Member(p.Name!) :
                classProperties.TryGetValue((op, p), out var cls) ? ClassOf(env, cls).PropertyName!.Value : ToKey(Value(env, p.Key));
            if (p.Kind is PartKind.Method or PartKind.Getter or PartKind.Setter)
            {
                var f = ((Operand.Code)p.Value).Function;
                Method(o, key, Closure(env, f, o, FunctionName(key, f.Kind)), f.Kind, true);
                continue;
            }
            Data(o, key, NamedValue(env, p.Value, key, p.Key != null), A.Ordinary);
        }
        return o;
    }

    private Dictionary<Op, Obj> templates => realm.Templates;

    // GetTemplateObject makes both arrays once for this site, even across calls.
    private object?[] Tagged(Frame env, Op op)
    {
        if (!templates.TryGetValue(op, out var cooked))
        {
            var texts = op.Parts.Where(p => p.Kind == PartKind.Text);
            var raw = ArrayOf(texts.Select(p => p.Name));
            Integrity("freeze", raw);
            cooked = ArrayOf(texts.Select(p => Value(env, p.Value)));
            Data(cooked, "raw", raw, A.None);
            Integrity("freeze", cooked);
            templates.Add(op, cooked);
        }
        return [cooked, .. op.Parts.Where(p => p.Kind != PartKind.Text).Select(p => Value(env, p.Value))];
    }

    private static Region? Branch(Op op, string role)
    {
        for (int i = 0; i < op.Regions.Count; i++)
            if (op.Regions[i].Role == role) return op.Regions[i];
        return null;
    }

    private async ValueTask<Completion> Statements(Frame env, List<Op> ops)
    {
        if (env.Code.HasDirectEval || env.Evaluated)
        {
            foreach (var step in ops)
                if (step.Kind == OpKind.Declare && step.Variable is { Kind: not VariableKind.Parameter } v)
                {
                    if (v.Kind == VariableKind.Var) Binding(env, v);
                    else env.Cells.TryAdd(v, new(Early));
                }
        }
        Variable? declared = null;
        foreach (var op in ops)
        {
            Tick();
            at = op.At;
            using var last = new LastUse(env, release.GetValueOrDefault(op));
            Completion result;
            switch (op.Kind)
            {
                case OpKind.Give when op.Detail == "statement":
                    env.Statement!.Value = Value(env, op.Operands[0]);
                    continue;
                case OpKind.Give: return Normal(Value(env, op.Operands[0]));
                case OpKind.Throw: return new(op.Kind, Value(env, op.Operands[0]), Place: op.At);
                case OpKind.Return:
                    var value = op.Operands.Count == 0 ? U : Value(env, op.Operands[0]);
                    if (env.Code.IsAsync && env.Code.IsGenerator && op.Operands.Count != 0)
                    {
                        result = await Await(value);
                        if (result.Abrupt) return result;
                        value = result.Value;
                    }
                    return new(op.Kind, value);
                case OpKind.Break or OpKind.Continue: return new(op.Kind, U, op.Name);
                case OpKind.New:
                    var ctor = op.Operands.Count == 0 ? Callee(env, op, U) : Value(env, op.Operands[0]);
                    result = Build(ctor, [.. Parts(env, op.Parts)]);
                    break;
                case OpKind.Class: result = MakeClass(env, op); break;
                case OpKind.CallSuper: result = Super(env, [.. Parts(env, op.Parts)]); break;
                case OpKind.Call when op.Target is Target.One { Function.Kind: FunctionKind.Static or FunctionKind.Fields } member:
                    var code = member.Function;
                    var info = ClassOf(env, code.Class!);
                    var owner = Require(Value(env, op.Operands[0]));
                    result = code.IsStatic ? StaticMembers(info, code, owner)
                        : Execute(new(code, info.Env) { This = owner, Home = info.Prototype }).GetAwaiter().GetResult();
                    break;
                case OpKind.Call or OpKind.CallTagged:
                    var self = op.Operands.Count == 0 ? U : Value(env, op.Operands[0]);
                    object? callee;
                    if (op.Held == null && op.Operands.Count == 0 && op.Target is Target.Library lib && lib.Name.Contains('.'))
                    {
                        // A qualified library call still has a receiver.
                        int dot = lib.Name.LastIndexOf('.');
                        self = Global(env, lib.Name[..dot]);
                        callee = Get(self, lib.Name[(dot + 1)..]);
                    }
                    else callee = op.Held == null ? Callee(env, op, self) : Value(env, op.Held);
                    object?[] args = op.Kind == OpKind.CallTagged ? Tagged(env, op) : [.. Parts(env, op.Parts)];
                    if (op.Detail == "direct eval" && callee == eval) result = Normal(Evaluate(Arg(args), env));
                    else if (op.Space is { } asked && IsRequire(env, callee)) result = Normal(Required(asked.File));
                    else if (env.Target == U && tails.Contains(op)) return new(OpKind.Return, new TailCall(callee, self, args));
                    else result = Apply(callee, self, args);
                    break;
                case OpKind.If:
                    string role = Truth(Value(env, op.Operands[0])) ? "then" : "else";
                    result = Branch(op, role) is { } r ? await Block(env.Block(), r.Body) : Normal(U);
                    break;
                case OpKind.Await: result = await Await(Value(env, op.Operands[0])); break;
                case OpKind.Yield:
                    var yielded = Value(env, op.Operands[0]);
                    result = env.Code.IsAsync ? await Await(yielded) : Normal(yielded);
                    if (!result.Abrupt) result = await Yield(env.Generator!, result.Value);
                    break;
                case OpKind.YieldAll: result = await Delegate(env.Generator!, Value(env, op.Operands[0])); break;
                case OpKind.Items when op.Item != null: result = await BindItems(env, op); break;
                case OpKind.Scope: result = await Scope(env.Block(), op); break;
                case OpKind.ForEach: result = await Each(env, op); break;
                case OpKind.Switch or OpKind.Loop or OpKind.With or OpKind.Try or OpKind.Label:
                    result = await Control(env, op);
                    break;
                default: result = Normal(Step(env, op, declared)); break;
            }
            if (result.Abrupt) return result;
            if (op.Result != null) env.Temps[op.Result.Id] = result.Value;
            declared = op.Kind == OpKind.Declare ? op.Variable : null;
        }
        return Normal(U);
    }

    // spec: CMP-HIL-027(1)
    private object? Step(Frame env, Op op, Variable? declared)
    {
        object? V(int i) => Value(env, op.Operands[i]);
        var variable = op.Variable!;
        string name = op.Name!;
        switch (op.Kind)
        {
            case OpKind.Global when op.Detail == "base": return env.Home?.Prototype;
            case OpKind.Global when op.Detail == "binding":
                if (variable != null && Shadow(env, variable) is { } added) return added;
                if (variable == null && Resolve(env, name) is { } resolvedName) return resolvedName;
                return With(env, name, variable);
            case OpKind.Load when op.Held != null && Value(env, op.Held) is Cell outer: return outer.Value;
            case OpKind.Global when op.Held != null && Value(env, op.Held) is Local found: return ReadLocal(found, name);
            case OpKind.Store when op.Held != null && Value(env, op.Held) is Cell saved: return saved.Value = V(0);
            case OpKind.Write when op.Held != null && Value(env, op.Held) is Local resolved: return AssignLocal(env, resolved, name, V(1));
            case OpKind.Global or OpKind.Load when op.Held != null && Value(env, op.Held) is Obj owner:
                return ReadBinding(env, owner, name);
            case OpKind.Global: return Global(env, name, op.Detail == "if there is one", op.Held != null);
            case OpKind.Using: Use(env, Load(env, variable), op.Detail == "await"); return U;
            case OpKind.Declare:
                if (variable.Kind == VariableKind.Catch) env.CatchParameter = variable;
                if (variable.Kind != VariableKind.Var && (variable.Kind != VariableKind.Parameter || !env.Cells.ContainsKey(variable)))
                {
                    if (env.Cells.TryGetValue(variable, out var existingCell)) existingCell.Value = U;
                    else env.Cells[variable] = new(U);
                }
                return U;
            case OpKind.Load: return Load(env, variable, op.Held != null);
            case OpKind.Store or OpKind.Write when op.Held != null && Value(env, op.Held) is Obj target:
                var assignedValue = V(op.Operands.Count - 1);
                WriteBinding(env, target, op.Variable?.Written ?? name, assignedValue);
                return assignedValue;
            case OpKind.Store:
                if (op.Held == null && Shadow(env, variable) is { } hidden) return hidden.Value = V(0);
                Variable? caught = null;
                if (op.Held == null && With(env, variable.Written, variable, out caught) is { } with)
                {
                    var value = V(0);
                    WriteBinding(env, with, variable.Written, value);
                    return value;
                }
                if (caught != null) variable = caught;
                if (variable.Kind == VariableKind.Var && scriptMembers.TryGetValue(new Operand.Named(variable), out var member))
                {
                    var stored = V(0);
                    if (!Set(global, member, stored, global) && env.Code.IsStrict) throw Fail("Cannot write " + member);
                    return stored;
                }
                var cell = Binding(env, variable);
                if (cell.Value == Early) throw Fail("Cannot access '" + variable.Name + "' before initialization", "ReferenceError");
                if (variable.Kind == VariableKind.Const && variable != declared) throw Fail("Assignment to constant variable");
                return cell.Value = V(0);
            case OpKind.Read or OpKind.ReadAccessor: return ReadMember(env, op, V(0), name);
            case OpKind.ReadAt: return At(env, op);
            case OpKind.Items: return new Spread([.. Values(V(0))]);
            case OpKind.Write or OpKind.WriteAccessor or OpKind.WriteAt:
                var receiver = op.Detail is "name" or "fixed" ? global : V(0);
                if (op.Detail == "fixed")
                {
                    if (!env.Code.IsStrict && OwnName(env, name)) return V(1);
                    throw Fail("Assignment to constant variable");
                }
                if (op.Detail == "name")
                {
                    // A qualified name assigns a property of its prefix.
                    int dot = name.LastIndexOf('.');
                    if (dot >= 0)
                    {
                        receiver = Global(env, name[..dot]);
                        name = name[(dot + 1)..];
                    }
                    else if (op.Held == null && Resolve(env, name) is { } localName)
                        return AssignLocal(env, localName, name, V(1));
                    else if (op.Held == null && NameOwner(env, name) is { } scope)
                    {
                        var assigned = V(1);
                        WriteBinding(env, scope, name, assigned);
                        return assigned;
                    }
                    else if (lexical.TryGetValue(name, out var binding))
                    {
                        // A global lexical binding can shadow a name supplied by the host.
                        if (binding.Value is not Operand.Named local) throw Fail("Assignment to constant variable");
                        var slot = Binding(binding.Frame, local.Variable);
                        if (slot.Value == Early) throw Fail("Cannot access '" + name + "' before initialization", "ReferenceError");
                        if (local.Variable.Kind == VariableKind.Const) throw Fail("Assignment to constant variable");
                        return slot.Value = V(1);
                    }
                    else if (env.Code.IsStrict && global.Lookup(name) == null) throw Fail(name + " is not defined", "ReferenceError");
                }
                var superBase = op.Detail != "super" ? null : op.Held == null ? env.Home?.Prototype : (Obj?)Value(env, op.Held);
                if (op.Kind == OpKind.WriteAt && Absent(op.Detail == "super" ? superBase : receiver)) throw Fail("Missing property base");
                var k = op.Kind == OpKind.WriteAt ? ToKey(V(1)) : Member(name);
                var data = NamedValue(env, op.Operands[^1], k, op.Kind == OpKind.WriteAt && op.Operands[1] is Operand.MemberKey);
                WriteMember(env, op, receiver, k, data, superBase);
                return data;
            case OpKind.Has:
                if (op.Class is { } declaring && op.Operands[0] is Operand.Constant privateName)
                {
                    var candidate = Require(V(1));
                    return FindClass(env, declaring) is { } ownerClass &&
                        ownerClass.Private.TryGetValue(candidate, out var hiddenFields) && hiddenFields.Own(privateName.Text) != null;
                }
                var key = V(0);
                return Has(Require(V(1)), ToKey(key));
            case OpKind.Delete:
                if (op.Detail == "super")
                {
                    foreach (var part in op.Operands) Value(env, part);
                    throw Fail("Nothing is deleted through super", "ReferenceError");
                }
                if (op.Operands[0] is Operand.Outside { Name: "names" }) return DeleteName(env, name);
                var obj = Box(V(0));
                var gone = name == null ? ToKey(V(1)) : Member(name);
                if (!Delete(obj, gone)) return env.Code.IsStrict ? throw Fail("Cannot delete " + StrKey(gone)) : false;
                mapped.Remove((obj, gone));
                return true;
            case OpKind.Object when op.Space is { } space: return OpenNamespace(env, space, op.Parts);
            case OpKind.Object or OpKind.Array: return Literal(env, op);
            case OpKind.Rest:
                var rest = Create();
                HashSet<Key> excluded = [];
                foreach (var operand in op.Operands.Skip(1)) excluded.Add(ToKey(Value(env, operand)));
                Copy(rest, V(0), excluded);
                return rest;
            case OpKind.Function:
                var f = op.Function!;
                if (op.Detail == "publish")
                {
                    if (env.Publish?.TryGetValue(f, out var publish) == true) publish(Code(env, f));
                    return U;
                }
                return env.Functions[f] = Closure(env, f);
            case OpKind.Import:
                if (op.Request is { } request) return Imported(env.Code.File, request, op.Name!);
                return Import(env, op.Space, V(0), op.Operands.Count > 1 ? V(1) : U, op.Detail);
            case OpKind.Regex: return PatternLiteral(name);
            case OpKind.Enum: return EnumValue(env, op);
            case OpKind.Element: return Element(env, op);
            case OpKind.Decorate: return Decorate(env, op);
            case OpKind.Isolate or OpKind.Unsupported: throw new Stop("Not run: " + Printer.Print(op));
            case OpKind.Narrow or OpKind.Claim or OpKind.View: return V(0);
            case OpKind.Key: return KeyValue(ToKey(V(0)));
            case OpKind.Text: return string.Concat(Parts(env, op.Parts).Select(Str));
            case OpKind.Unary when name == "there":
                var source = V(0);
                return Absent(source) ? throw Fail("Cannot destructure " + Str(source)) : source;
            case OpKind.Unary when name == "numeric": return Numeric(V(0));
            case OpKind.Unary: return Unary(name, V(0));
            case OpKind.Binary when op.Detail == "count":
                var before = Numeric(V(0));
                return Binary(name, before, before is BigInteger ? BigInteger.One : (object)1d);
            case OpKind.Binary: return Binary(name, V(0), V(1));
            case OpKind.Same: return Same(V(0), V(1)) == (name == "===");
            case OpKind.LooselySame: return Loose(V(0), V(1)) == (name == "==");
            case OpKind.InstanceOf: return InstanceOf(V(0), V(1));
            case OpKind.Absent: return Absent(V(0));
            case OpKind.Missing: return V(0) == U;
            case OpKind.Truth: return Truth(V(0));
            case OpKind.TypeOf: return TypeOf(V(0));

            case OpKind.Debugger: return U;
            default: throw new Stop("Not run: " + Printer.Print(op));
        }
    }
}
