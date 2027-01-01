using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Combine;

internal enum Hold { Direct, Local, Captured, Field, Optional, Item, Map, Module, Default, Rest }
internal enum Pass { Direct, Argument, Return, Spread, Destructure, Callback, View, Widen, Import, Await, Yield }
internal enum End { Read, Write, Call, Compare, Iterate, Print, Json, Copy, Sort, Catch }

internal sealed partial record Sample(int Seed, Value Value, Hold Hold, Pass Pass, End End, bool Trace, bool Factory, bool Inline = false)
{
    internal Wide? Plan { get; init; }
    internal bool SmallHeap { get; init; }
    internal string Sibling => $"u{Seed}.ts";

    // Permute the product, so consecutive seeds do not all exercise one operation.
    // spec: CMP-HIL-028(1)
    internal static Sample From(int seed)
    {
        long code = seed * 7919L + 31;
        int Take(int count)
        {
            var digit = (int)(code % count);
            code /= count;
            return digit;
        }
        return new(seed, Value.All[Take(Value.All.Length)], (Hold)Take(Enum.GetValues<Hold>().Length),
            (Pass)Take(Enum.GetValues<Pass>().Length), (End)Take(Enum.GetValues<End>().Length), true, true)
        {
            Plan = seed >= Wide.First ? Wide.Pick(seed) : null,
            SmallHeap = seed % 3 == 0,
        };
    }

    internal string Entry => $"p{Seed}.ts";
    internal string Library => $"v{Seed}.ts";
    internal string Label => (SmallHeap ? "small/" : "") + (Plan?.Label ?? $"{Value.Name}/{Hold}/{Pass}/{End}");

    internal TypeScriptSourceFile[] Sources()
    {
        if (Plan != null) return Plan.Sources(this);
        var lines = new List<string>();
        if (Trace) lines.Add("function log(s:string) { console.log(s); }");
        if (Value.Prelude.Length > 0) lines.Add(Value.Prelude);
        var type = Value.Type;
        if (Inline)
        {
            lines.Add(Variable().Replace(Finish(), _ => $"({Value.Expression})"));
            return [new(Entry, Source())];
        }
        if (Factory) lines.Add($"function make(): {type} {{ log('make'); return {Value.Expression}; }}");
        var init = Factory ? "make()" : Value.Expression;
        lines.Add($"const original: {type} = {init};");
        var held = Hold switch
        {
            Hold.Local => $"function local() {{ let saved: {type} = original; log('local'); return saved; }}\nconst held = local();",
            Hold.Captured => $"function capture(v:{type}) {{ return () => {{ log('capture'); return v; }}; }}\nconst held = capture(original)();",
            Hold.Field => $"const record = {{ value: original }};\nconst held = record.value;",
            Hold.Optional => $"const record: {{ value?: {type} }} = {{}};\nlog('set'); record.value = original;\nconst held = record.value;",
            Hold.Item => $"const list: Array<{type}> = [original];\nconst held = list[0];",
            Hold.Map => $"const table = new Map<string,{type}>();\nfunction key() {{ log('key'); return 'k'; }}\nlog('set'); table.set(key(), original);\nconst held = table.get(key()) ?? original;",
            Hold.Module => $"let shared: {type} = original;\nfunction fetchValue() {{ log('fetch'); return shared; }}\nconst held = fetchValue();",
            Hold.Default => $"function saved(v:{type} = original) {{ log('default'); return v; }}\nconst held = saved();",
            Hold.Rest => $"function saved(...args:Array<{type}>) {{ log('rest'); return args[0]; }}\nconst held = saved(original);",
            _ => "",
        };
        if (held.Length != 0) lines.Add(held);
        var input = held.Length == 0 ? "original" : "held";
        TypeScriptSourceFile? library = null;
        if (Pass == Pass.Import)
        {
            lines.Add($"export {{ {input} as sent, original as initial }};");
            library = new(Library, Source());
            lines.Clear();
            lines.Add($"import {{ sent as x, initial as original }} from './{Library}';");
            if (Trace) lines.Add("function log(s:string) { console.log(s); }");
        }
        else
        {
            var step = Pass switch
            {
                Pass.Argument when Trace => $"function send(first:number,v:{type},last:number) {{ log('arg'); return v; }}\nfunction mark(n:number) {{ console.log(n); return n; }}\nconst x = send(mark(1), {input}, mark(2));",
                Pass.Argument => $"function send(v:{type}) {{ return v; }}\nconst x = send({input});",
                Pass.Return => $"function send(): {type} {{ log('return'); return {input}; }}\nconst x = send();",
                Pass.Spread => $"function send(v:{type}) {{ log('arg'); return v; }}\nconst pack: [{type}] = [{input}];\nconst x = send(...pack);",
                Pass.Destructure => $"const [x] = [{input}];",
                Pass.Callback => $"const x = [{input}].map(v => {{ log('callback'); return v; }})[0];",
                Pass.View => $"const full = {{ extra: 1, item: {input} }};\nfunction project(v:{{item: {type}}}) {{ log('view'); return v.item; }}\nconst x = project(full);",
                Pass.Widen => $"function widen<T>(v:T): T | undefined {{ log('widen'); return v; }}\nconst x = widen({input}) ?? {input};",
                Pass.Await => $"log('await'); const x = (await Promise.resolve({{ item: {input} }})).item; log('resume');",
                Pass.Yield => $"function* send() {{ log('yield'); yield {input}; }}\nconst [x] = send();",
                _ => $"const x = {input};",
            };
            lines.Add(step);
        }
        var finish = Finish();
        if (Pass == Pass.Direct && !finish.Contains("original", StringComparison.Ordinal))
        {
            lines.RemoveAt(lines.Count - 1);
            lines[^1] = lines[^1].Replace($"const {input}", "const x", StringComparison.Ordinal);
        }
        lines.Add(finish);
        var main = new TypeScriptSourceFile(Entry, Source());
        return library == null ? [main] : [main, library];

        string Source()
        {
            var text = string.Join('\n', lines);
            if (!Trace) text = TraceCall().Replace(text, "");
            return text;
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"log\('[a-z]+'\);\s*")]
    private static partial System.Text.RegularExpressions.Regex TraceCall();

    internal bool CanInline => !Finish().Contains("original", StringComparison.Ordinal) &&
        Variable().Count(Finish()) == 1;

    [System.Text.RegularExpressions.GeneratedRegex(@"\bx\b")]
    private static partial System.Text.RegularExpressions.Regex Variable();

    private string Finish() => End switch
    {
        End.Write when Value.Write != null => $"log('write'); {Value.Write}; console.log({Value.Read});",
        End.Write => "const box2 = { v: x }; log('write'); box2.v = original; console.log(box2.v);",
        End.Call when Value.Call != null => $"console.log({Value.Call});",
        End.Call => "function call<T>(v:T) { log('call'); return v; } console.log(call(x));",
        End.Compare => "console.log(x === original, Object.is(x, original));",
        End.Iterate => $"for (const item of {Value.Iterate ?? "[x]"}) {{ log('item'); console.log(item); }}",
        End.Print => "console.log(x);",
        End.Json when Value.Name == "bigint" => "console.log(JSON.stringify(String(x)));",
        End.Json => "console.log(JSON.stringify({ item: x }));",
        End.Copy => Value.Copy ?? "console.log([... [x]]);",
        End.Sort when Value.Name is "array" or "typed" => "log('sort'); x.sort((a,b) => { log('compare'); return a-b; }); console.log(x.join());",
        End.Sort => "const rows = [{ k:2, v:x }, { k:1, v:original }]; rows.sort((a,b) => { log('compare'); return a.k-b.k; }); console.log(rows[0].v);",
        End.Catch => "try { log('throw'); throw x; } catch (e) { log('catch'); console.log(e === x); }",
        _ => $"console.log({Value.Read});",
    };
}
