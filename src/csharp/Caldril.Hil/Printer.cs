using System.Text;
namespace Caldril.Hil;

// The text of a program: for people to read, and for tests to compare. With lines, each step ends in `@` and the line
// of the source it is from.
public static class Printer
{
    private static string Asked(Request request) =>
        (request.Phase == null ? "" : request.Phase + " ") + request.Specifier +
        (request.Attributes == null ? "" : " with { " + string.Join(", ", request.Attributes.Select(a => a.Name + " = " + a.Value)) + " }");

    public static string Print(Module module, bool lines = false)
    {
        var text = new StringBuilder();
        text.Append("module ").Append(module.File).AppendLine(module.IsScript ? "  (a script)" : module.IsCommonJs ? "  (CommonJS)" : "");
        foreach (var request in module.Requests) text.Append("  asks for ").Append(Asked(request)).AppendLine(request.File is null ? ", which is not here" : "");
        if (module.Jsx is { } jsx) text.Append("  JSX is ").AppendLine(jsx.Source is { } made ? $"{jsx.Factory} of {made}" : jsx.Factory);
        foreach (var export in module.Exports)
            text.Append("  export ").Append(export.Name).AppendLine(export.From is { } from ? $" is {(export.Of is null or "*" ? "" : export.Of + " of ")}{Asked(from)}" : export.Value?.ToString() is { } value && value != export.Name ? $" is {value}" : "");
        foreach (var global in module.Globals)
            text.Append("  global ").Append(global.Name).Append(global.Value.ToString() is { } value && value != global.Name ? $" is {value}" : "").AppendLine(global.IsMember ? $", also {Operand.Globals}.{global.Name}" : "");
        if (module.Refusal is { } refusal) text.Append("  ; refused at ").Append(refusal.At).Append(": ").AppendLine(refusal.Message);
        foreach (var error in module.Errors.Take(20)) text.Append("  ; TypeScript: ").AppendLine(error.Message);
        foreach (var c in module.Classes)
        {
            text.AppendLine().Append("class ").Append(c.Name).Append(c.BaseText is { } b ? $" extends {b}" : "").AppendLine(c.Decorators is { } rules ? $"  ({rules.ToString().ToLowerInvariant()} decorators)" : "");
            foreach (var field in c.Fields)
                text.Append("  ").Append(field.IsStatic ? "static " : "").Append(field.IsReadonly ? "readonly " : "").Append(field.IsAccessor ? "accessor " : "").Append(field.Name).Append(": ").Append(field.Type.Text).AppendLine(field is { IsAccessor: true, After: > 0 } ? $"  (after {field.After} of its functions)" : "");
        }
        foreach (var function in module.Functions)
        {
            if (function.Body.Count == 0 && function.Kind is FunctionKind.Module or FunctionKind.Fields or FunctionKind.Static) continue;
            text.AppendLine();
            Print(function, text, lines);
        }
        return text.ToString();
    }

    public static void Print(Function f, StringBuilder text, bool lines = false)
    {
        text.Append(f is { IsStatic: true, Kind: not FunctionKind.Static } ? "static " : "").Append(f.IsAsync ? "async " : "").Append(f.Kind switch
        {
            FunctionKind.Module => "start",
            FunctionKind.Fields => "fields",
            FunctionKind.Static => "static",
            FunctionKind.Getter => "get",
            FunctionKind.Setter => "set",
            FunctionKind.Constructor => "constructor",
            FunctionKind.Method => "method",
            _ => "func",
        }).Append(f.IsGenerator ? "* " : " ").Append('@').Append(f.Name);
        if (f.Kind is not (FunctionKind.Module or FunctionKind.Fields or FunctionKind.Static))
            text.Append('(').AppendJoin(", ", f.Parameters.Select(static p => $"{(p.Changes ? "let " : "")}{(p.IsRest ? "..." : "")}{p.Name}: {p.Type.Text}")).Append(") -> ").Append(f.Result.Text);
        if (f.Key is { } key) text.Append("  under ").Append(key);
        if (f is { IsGenerator: true, ParameterSteps: > 0 }) text.Append("  (a call runs the first ").Append(f.ParameterSteps).Append(')');
        if (f.HasDirectEval) text.Append("  (direct eval)");
        if (!f.IsStrict) text.Append(f.SharesArguments ? "  (not strict, shares `arguments`)" : "  (not strict)");
        text.AppendLine(From(f.At, lines));
        var e = f.Effects;
        if (e.Grants.Count > 0) text.Append("  uses     ").AppendJoin(", ", e.Grants.Order(StringComparer.Ordinal)).AppendLine();
        if (e.Packages.Count > 0) text.Append("  enters   ").AppendJoin(", ", e.Packages.Order(StringComparer.Ordinal)).AppendLine();
        if (e.Through.Count > 0) text.Append("  and what ").AppendJoin(", ", e.Through.Order(StringComparer.Ordinal)).AppendLine(" does");
        if (e.IsOpen) text.AppendLine("  and anything: it calls what is not known");
        if (e.Suspends) text.AppendLine("  suspends");
        if (e.StartsFibers) text.AppendLine("  starts   fibers");
        if (e.RunsLater) text.AppendLine("  leaves   code to run later");
        if (f.Captures.Count > 0) text.Append("  captures ").AppendJoin(", ", f.Captures.Select(static v => (v.Changes ? "let " : "") + v.Name)).AppendLine();
        Block(f.Body, 1, text, lines);
    }

    // One operation, without the regions inside it.
    public static string Print(Op op) => (op.Result is { } r ? $"{r} = " : "") + Line(op) + (Notes(op) is { Length: > 0 } notes ? "  ; " + notes : "");

    private static string From(Place at, bool lines) => lines ? $"  @{at.Line}" : "";

    private static void Block(IEnumerable<Op> ops, int depth, StringBuilder text, bool lines)
    {
        Op? declared = null;
        foreach (var op in ops)
        {
            // A variable and its first value are one line.
            if (declared is not null && !(op.Kind == OpKind.Store && op.Variable == declared.Variable))
                text.Append(' ', depth * 2).Append(Line(declared)).AppendLine(From(declared.At, lines));
            var isFirst = declared is not null && op.Kind == OpKind.Store && op.Variable == declared.Variable;
            var line = new string(' ', depth * 2) + (op.Result is { } r ? $"{r} = " : "") + (isFirst ? $"{Line(declared!)} = {op.Operands[0]}" : Line(op));
            declared = op.Kind == OpKind.Declare ? op : null;
            if (declared is not null) continue;
            var notes = Notes(op);
            text.Append(line);
            if (notes.Length > 0) text.Append(line.Length < 56 ? new string(' ', 56 - line.Length) : "  ").Append("; ").Append(notes);
            text.AppendLine(From(op.At, lines));
            foreach (var region in op.Regions)
            {
                if (!(op.Regions.Count == 1 && region.Role is "body" or "then"))
                    text.Append(' ', depth * 2).Append(region.Role).Append(region.Test is { } test ? $" {test}" : "").AppendLine(":");
                Block(region.Body, depth + 1, text, lines);
            }
        }
        if (declared is not null) text.Append(' ', depth * 2).Append(Line(declared)).AppendLine(From(declared.At, lines));
    }

    private static string Args(IEnumerable<Operand> operands) => string.Join(", ", operands);

    private static string Line(Op op)
    {
        var a = op.Operands;
        string At(int i) => i < a.Count ? a[i].ToString()! : "?";
        return op.Kind switch
        {
            OpKind.Load => op.Variable!.Name + Now(op),
            OpKind.Store => $"{op.Variable!.Name} = {At(0)}",
            OpKind.Declare => $"{op.Variable!.Kind.ToString().ToLowerInvariant()} {op.Variable.Name}: {op.Variable.Type.Text}{(op.Variable is { IsPerTurn: true, IsCaptured: true, Changes: true } ? " (a new one each turn)" : "")}",
            OpKind.Global => $"global {op.Name}{(op.Detail is { } asked and not Op.Added ? ", " + asked : "")}",
            OpKind.Read => $"read {Owner(op)}{Member(op.Name)}{Now(op)}",
            OpKind.ReadAccessor => $"run get {Owner(op)}{Member(op.Name)}",
            OpKind.ReadAt => $"read {Owner(op)}[{At(1)}]",
            OpKind.Write => op.Detail is "name" or "fixed" ? $"write {op.Detail} {op.Name} = {At(1)}" : $"{(op.Detail is "define" ? "define" : op.Detail is "behind" ? "define behind" : op.Detail is "first" ? "write first" : "write")} {Owner(op)}{Member(op.Name)} = {At(1)}",
            OpKind.WriteAccessor => $"run set {Owner(op)}{Member(op.Name)} = {At(1)}",
            OpKind.WriteAt => $"{(op.Detail is "define" ? "define" : op.Detail is "behind" ? "define behind" : op.Detail is "first" ? "write first" : "write")} {Owner(op)}[{At(1)}] = {At(2)}",
            OpKind.Delete => op.Name is { } gone ? $"delete {Owner(op)}{Member(gone)}" : $"delete {Owner(op)}[{At(1)}]",
            OpKind.Has => $"{At(0)} in {At(1)}",
            OpKind.Call => $"{(op.StartsFiber ? "start" : "call")} {Callee(op)}({Parts(op.Parts)})",
            OpKind.New => $"new {(a.Count > 0 ? At(0) : op.Target?.ToString())}({Parts(op.Parts)})",
            OpKind.CallSuper => $"call super({Parts(op.Parts)})",
            OpKind.CallTagged => $"call {Callee(op)} with ({Parts(op.Parts)})",
            OpKind.Import when op.Request is { } request => $"import {op.Name} from {Asked(request)}",
            OpKind.Import => (op.Detail == null ? "import " : $"import.{op.Detail} ") + Args(a),
            OpKind.Isolate => $"isolate {op.Target}{(a.Count > 0 ? $" with {Args(a)}" : "")}{(op.Detail is { } d ? $" ({d})" : "")}",
            OpKind.Unary => $"{op.Name} {At(0)}",
            OpKind.Binary => $"{At(0)} {op.Name} {At(1)}{(op.Detail is { } on ? $" as {on}" : "")}",
            OpKind.Same or OpKind.LooselySame => $"{At(0)} {op.Name} {At(1)}",
            OpKind.Absent => $"absent {At(0)}",
            OpKind.Missing => $"missing {At(0)}",
            OpKind.Truth => $"truth {At(0)}",
            OpKind.TypeOf => $"typeof {At(0)}",
            OpKind.InstanceOf => $"{At(0)} instanceof {At(1)}",
            OpKind.Text => $"text {Parts(op.Parts)}",
            OpKind.Regex => $"regex {op.Name}",
            OpKind.Key => $"key {At(0)}",
            OpKind.Object when op.Space is { } space => $"namespace {space.Name} {{ {Parts(op.Parts)} }}",
            OpKind.Object => $"object {{ {Parts(op.Parts)} }}",
            OpKind.Array => $"array [{Parts(op.Parts)}]",
            OpKind.Function => op.Detail == "publish" ? $"publish @{op.Function!.Name}" : $"function @{op.Function!.Name}",
            OpKind.Class => $"class {op.Class!.Name}{(a.Skip(op.Class.Base is null ? 0 : 1).ToList() is { Count: > 0 } keys ? $" with keys {Args(keys)}" : "")}",
            OpKind.Decorate => $"decorate {op.Detail} {(a[0] is Operand.Temp made ? made.ToString() : op.Class!.Name)}{(a.Count > 1 ? $"[{At(1)}]" : op.Name is { } member ? "." + member : "")} with {Parts(op.Parts)}",
            OpKind.Enum => $"enum {op.Name} {{ {string.Join(", ", op.Parts.Select(static part => $"{part.Name} = {part.Value}"))} }}",
            OpKind.Rest => $"rest {At(0)} without {Args(a.Skip(1))}",
            OpKind.Items => op.Item is { } items ? $"with items {items} of {At(0)}, {op.Name}" : $"items {At(0)}{(op.Name is { } n ? $" {n}" : "")}",
            OpKind.Scope => "scope",
            OpKind.Element => $"element <{(op.Name is { Length: > 0 } tag ? tag : op.Target?.ToString())}> {{ {Parts(op.Parts)} }}{(op.Held is { } maker ? $" by {maker}{(a.Count > 0 ? $" of {At(0)}" : "")}" : "")}",
            OpKind.Narrow => $"narrow {At(0)} : {op.Result?.Type.Text}",
            OpKind.Claim => $"claim {At(0)} : {op.Result?.Type.Text}",
            OpKind.View => $"view {At(0)} : {op.Name}",
            OpKind.Await => $"await {At(0)}",
            OpKind.Yield => $"yield {At(0)}",
            OpKind.YieldAll => $"yield* {At(0)}",
            OpKind.If => $"if {At(0)}",
            OpKind.Loop => $"loop{(op.Name is { } l ? " " + l : "")}",
            OpKind.ForEach => $"for each {op.Item} {op.Name} {At(0)}{(op.Detail is { } label ? " " + label : "")}",
            OpKind.Switch => $"switch {At(0)}{(op.Name is { } s ? " " + s : "")}",
            OpKind.Try => "try",
            OpKind.Label => $"label {op.Name}",
            OpKind.Break => $"break {op.Name}",
            OpKind.Continue => $"continue {op.Name}",
            OpKind.Return => a.Count == 0 ? "return" : $"return {At(0)}",
            OpKind.Throw => $"throw {At(0)}",
            OpKind.With => $"with {At(0)}",
            OpKind.Give => op.Detail == "statement" ? $"statement value {At(0)}" : $"give {At(0)}",
            OpKind.Using => $"{(op.Detail is { } how ? how + " " : "")}using {op.Variable!.Name}",
            OpKind.Debugger => "debugger",
            OpKind.Unsupported => $"unsupported \"{op.Name}\"({Args(a)})",
            _ => op.Kind.ToString(),
        };
    }

    private static string Member(string? name) => name is ['[' or '#', ..] || !string.IsNullOrEmpty(name) && name.All(static c => char.IsLetterOrDigit(c) || c is '_' or '$') ? "." + name : $"[\"{name}\"]";

    // A variable or member that a test has shown to be less than its type says.
    private static string Now(Op op) => op.From is null ? "" : $" : {op.Result?.Type.Text}";

    private static string Owner(Op op) => op.Detail == "super" ? "super" : op.Operands[0].ToString()!;

    private static string Callee(Op op) => op.Target switch
    {
        _ when op.Held is { } held => op.Operands.Count == 0 ? held.ToString()! : $"{held} of {op.Operands[0]}",
        _ when op.Detail == "super" => $"super.{op.Name}",
        Target.OneOf m when op.Operands.Count > 0 => $"{op.Operands[0]}.{op.Name}",
        Target.Through or Target.Library or Target.Open when op.Operands.Count > 0 && op.Name is { } name => $"{op.Operands[0]}.{name}",
        { } t => t.ToString()!,
        _ => "?",
    };

    private static string Parts(IReadOnlyList<Part> parts) => string.Join(", ", parts.Select(static p => p.Kind switch
    {
        PartKind.Spread => $"...all {p.Value}{(p.Name is { } among ? " as " + among : "")}",
        PartKind.Hole => "nothing",
        // Both are the same text where nothing in it is escaped.
        PartKind.Text => p.Value.ToString() == $"\"{p.Name}\"" ? $"text {p.Value}" : $"text {p.Value} written `{p.Name!.ReplaceLineEndings("\\n")}`",
        PartKind.Prototype => $"prototype {p.Value}",
        PartKind.Item when p.Key is { } parameter => $"{p.Value} on parameter {parameter}",
        PartKind.Member => $"{p.Name}: {p.Value}",
        PartKind.Computed => $"[{p.Key}]: {p.Value}",
        PartKind.Method => $"{p.Name}(): {p.Value}",
        PartKind.Getter => $"get {p.Name}: {p.Value}",
        PartKind.Setter => $"set {p.Name}: {p.Value}",
        _ => p.Value.ToString(),
    }));

    private static string Notes(Op op)
    {
        List<string> notes = [];
        if (op is { Kind: OpKind.Global or OpKind.Load or OpKind.Store or OpKind.Write or OpKind.ReadAt or OpKind.WriteAt, Held: { } binding })
            notes.Add($"through {binding}");
        if (op.IsOpen) notes.Add("not known");
        switch (op.Target)
        {
            case Target.OneOf { Functions.Count: > 1 } m when op.Kind != OpKind.New: notes.Add($"one of {m.Functions.Count}: {string.Join(", ", m.Functions.Take(3).Select(static f => "@" + f.Name))}"); break;
            case Target.OneOf { Functions: [var only] } when op.Kind != OpKind.New: notes.Add("@" + only.Name); break;
            case Target.Through t: notes.Add($"whatever {t.Member} is"); break;
            case Target.Package p when op.Held is not null || op is { Kind: OpKind.New, Operands.Count: > 0 }: notes.Add(p.ToString()); break;
            case Target.OneOf { And: { } and }: notes.Add($"then {and}"); break;
            case Target.Library l when op.Kind != OpKind.New && op.Operands is [not Operand.Outside, ..]: notes.Add(l.Name); break;
        }
        if (op is { Kind: not (OpKind.Class or OpKind.Decorate), Class: { } own }) notes.Add($"private to {own.Name}");
        if (op is { Kind: OpKind.Import or OpKind.Call, Space: { } module }) notes.Add(module.Name);
        if (op is { Kind: OpKind.Class, Target: { } code }) notes.Add($"runs {code}");
        if (op.RunsLater) notes.Add("runs it later");
        if (op.Reaches.Count > 0) notes.Add($"{(op.Kind == OpKind.Isolate ? "copies" : "shares")} {string.Join(", ", op.Reaches.Take(6).Select(static v => (v.Changes ? "let " : "") + v.Name))}{(op.Reaches.Count > 6 ? $" and {op.Reaches.Count - 6} more" : "")}");
        if (Grants.Of(op) is { } grant) notes.Add($"needs {grant}");
        if (op.From is { } from) notes.Add($"was {from.Text}");
        if (op.Kind == OpKind.View && op.Detail is { } why) notes.Add((op.Path is { } path ? path + ": " : "") + why);
        if (op.Detail == "direct eval") notes.Add("direct eval");
        if (op.Detail == "or absent") notes.Add("undefined where there is none");
        if (op.Kind == OpKind.Claim) notes.Add(op.Detail switch { "any" => "nothing is known of an `any`", "!" => "written `!`", "finished" => "not all of it is there yet", "the groups of a match" or "a number as one of an enum" or "{} where object is asked for" => op.Detail, { } said when said.StartsWith("as", StringComparison.Ordinal) => "written `as`" + said[2..], _ => "written so" });
        foreach (var one in Enum.GetValues<Relies>())
            if (one != Relies.None && op.Relies.HasFlag(one)) notes.Add("if " + Word(one));
        return string.Join("; ", notes);
    }

    public static string Word(Relies one) => one switch
    {
        Relies.PlainMember => "plain data",
        Relies.DeclaredMember => "it is the declared one",
        Relies.FixedGlobal => "the global is intact",
        Relies.InRange => "in range",
        Relies.KeyPresent => "the key is there",
        Relies.Unchanged => "unchanged since the test",
        Relies.AllShown => "all is shown",
        Relies.Converts => "it converts as meant",
        Relies.ClaimHolds => "the claim holds",
        Relies.ViewHolds => "the view holds",
        Relies.HasObject => "it is called on its object",
        Relies.FirstValue => "it has its first value",
        Relies.PredicateHolds => "the type test is right",
        Relies.OverloadHolds => "the overload is right",
        Relies.NoHoles => "no item is left out",
        Relies.SameLength => "the length stays",
        Relies.LibraryHolds => "the library's type is right",
        _ => one.ToString(),
    };
}
