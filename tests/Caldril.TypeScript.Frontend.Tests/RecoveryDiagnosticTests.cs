using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class RecoveryDiagnosticTests
{
    [Theory]
    [InlineData("function twice(x:number){return x*2} console.log(twice(-3),twice(1.25));", "-6 2.5")]
    [InlineData("function add({a,b}:{a:number,b:number}){return a+b} console.log(add({a:1,b:-2}));", "-1")]
    [InlineData("function size(x:unknown){return typeof x==='string'?x.length:0} console.log(size('abc'),size(1),size(false));", "3 0 0")]
    [InlineData("const bump=(x:number)=>x+1; console.log([0,-2].map(bump).join(','),bump(4));", "1,-1 5")]
    [InlineData("function f(n:number):number{return n===0?1:f(n-1)} console.log(f(2));", "1")]
    [InlineData("function present(x?:string){return x!==undefined && x!==\"\"} console.log(present(''),present('0'),present());", "false true false")]
    [InlineData("function view(xs:number[]):readonly number[]{return xs} const a=[2]; const b=view(a); a[0]=9; console.log(b.at(0));", "9")]
    [InlineData("function f(a:(number|string)[]){a.push('s');}const a:(number|string)[]=[1];f(a);console.log(a.at(1));", "s")]
    [InlineData("function second(xs:number[]){return xs.at(1)??-1;}console.log(second([]),second([2,0]),second([1]));", "-1 0 -1")]
    [InlineData("function count(s:string){let total=0;for(const point of s){total++}return total} console.log(count('a😀b'),count(''));", "3 0")]
    [InlineData("type T={a:string,b:number};function f(x:T,k:keyof T){return x[k];}console.log(f({a:'v',b:2},'b'));", "2")]
    [InlineData("const y=Array.from({length:2},(_,i)=>i);console.log(y.at(1));", "1")]
    [InlineData("const r:IteratorResult<number,unknown>={value:2,done:true};if(typeof r.value==='number') console.log(r.value);", "2")]
    [InlineData("type T={a?:string,b?:number};function f(x:T,k:keyof T){if(typeof x[k]==='string')return x[k].toUpperCase();return '-';}console.log(f({a:'v',b:2},'a'));", "V")]
    public async Task CorrectedPrograms(string source, string output)
    {
        Assert.Empty((await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, source)).Diagnostics.Items);
        Assert.Equal(output, (await Toolchain.RunLevel4Async(source)).StandardOutput.Trim());
    }

    // spec: CMP-HIL-022(2). Both levels index UTF-16 code units.
    [Fact]
    public async Task StringIndexingUsesCodeUnitsAtBothLevels()
    {
        const string source = "const s='😀'; console.log(s.at(1)?.charCodeAt(0), s.at(2)??'missing');";
        var older = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", source)]);
        Assert.Equal(0, older.ExitCode);
        Assert.Equal("56832 missing", older.StandardOutput.Trim());

        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("56832 missing", run.StandardOutput.Trim());
    }

    // A read that tests for absence gives undefined outside the array or string, so its fallback runs.
    [Theory]
    [InlineData("function second(xs:number[]):number {return xs[1] ?? -1;}")]
    [InlineData("function f(s:string,i:number){return (s[i]) ?? '-';}")]
    [InlineData("function f(xs:(number|undefined)[]){return xs[1] ?? -1;}")]
    [InlineData("function f(xs:(number|null)[]){return xs[1] ?? -1;}")]
    public async Task AFallbackForAMissingElementIsNotWarned(string source) =>
        Assert.Empty((await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, source)).Diagnostics.Items);

    // spec: CMP-SOURCE-009(1). A getter with no return has one error, TS2378 at its name;
    // a getter that returns on some paths only keeps the missing-return error.
    [Theory]
    [InlineData("class G { get v(): number { } }", "TS2378", "v")]
    [InlineData("class G { f = true; get v(): number { if (this.f) return 1; } }", "TS2366", "number")]
    public async Task GetterWithoutReturn(string source, string? code, string at)
    {
        var level4 = await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, source);
        Assert.Null(level4.Image);
        if (code == "TS2378")
        {
            Assert.Equal([("TS2378", "v"), ("TS2355", "number")],
                level4.Diagnostics.Items.Select(d => (d.ExternalCode ?? "", Text(source, d.Span))));
        }
        else
            Assert.Equal((code, at), Assert.Single(level4.Diagnostics.Items.Select(d => (d.ExternalCode, Text(source, d.Span)))));

        var layout = await CompileDiagnostics.CheckAsync(source);
        Assert.Equal(level4.Diagnostics.Items.Select(d => (d.ExternalCode, d.Span.Start, d.Span.Length)),
            layout.Items.Select(d => (d.ExternalCode, d.Span.Start, d.Span.Length)));
    }

    private static string Text(string source, Caldril.Core.SourceSpan span) => source.Substring(span.Start, span.Length);

    // CMP-HIL-007. These diagnostics and their advice belong to the typed layout.
    [Theory]
    [InlineData("(number|string)[]", DiagnosticRefusal.OutOfProfile)]
    public async Task ArrayReturn(string target, DiagnosticRefusal kind)
    {
        var source = $"function view(xs:number[]):{target}{{return xs;}}";
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        // Both array types are supported, and TypeScript accepts the
        // conversion. Sharing their incompatible storage is refused, with
        // the return type as context: for good where a write could then store
        // a wrong element, and until such a view is built where none can.
        Assert.Equal(kind, error.Refusal);
        Assert.Equal(source.LastIndexOf("xs", StringComparison.Ordinal), error.Span.Start);
        Assert.Contains("Giving one object two incompatible writable types", error.Message);
        Assert.Contains("Expose a readonly view or copy the fields.", error.Message);
    }

    [Fact]
    public async Task BindingPattern()
    {
        const string source = "function add({a,b}) {return a+b;}";
        var errors = (await CompileDiagnostics.CheckAsync(source)).Items;
        Assert.Equal(["a", "b"], errors.Select(error => Text(source, error.Span)));
        Assert.All(errors, error =>
        {
            Assert.Equal("TS7031", error.ExternalCode);
            Assert.Equal($"Binding element '{Text(source, error.Span)}' implicitly has an 'any' type.", error.Message);
            Assert.Contains(error.Notes, note => note.Message.Contains("binding pattern", StringComparison.Ordinal));
        });
    }

    [Theory]
    [InlineData("function twice(x) { return x*2; }", "x: number")]
    [InlineData("const bump=x=>x+1;", "where the arrow is defined")]
    [InlineData("function id<T>(x:T):T{return x;} function f(x){return id(x);}console.log(f(1));", "For input of any type write 'unknown'")]
    public async Task ImplicitParameter(string source, string advice)
    {
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        Assert.Equal("TS7006", error.ExternalCode);
        Assert.Equal("Parameter 'x' implicitly has an 'any' type.", error.Message);
        Assert.Equal("x", Text(source, error.Span));
        var note = Assert.Single(error.Notes);
        Assert.Equal(error.Span, note.Span);
        Assert.Contains(advice, note.Message);
        Assert.Contains("'unknown', and test the value", note.Message);
    }

    [Fact]
    public async Task ImportedParameter()
    {
        var (_, diagnostics) = CompileDiagnostics.Check(new TypeScriptProject("program",
            [new("lib.ts", "export function f(x){return x+1;}"), new("main.ts", "import {f} from './lib.ts'; console.log(f(2));")],
            "main.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal("TS7006", error.ExternalCode);
        Assert.Equal((1, 18, 1), (error.Span.Source.Value, error.Span.Start, error.Span.Length));
    }

    [Fact]
    public async Task AConstructorErrorKeepsCallbackAndIndependentParameterDiagnostics()
    {
        const string source = "class A {} const y=A(2).map((_,i)=>i); const f=x=>x;";
        var errors = (await CompileDiagnostics.CheckAsync(source)).Items;
        var callee = Assert.Single(errors, e => e.ExternalCode == "TS2348");
        Assert.Equal("A(2)", Text(source, callee.Span));
        Assert.Contains("Write 'new'", Assert.Single(callee.Notes).Message);
        Assert.Equal(["_", "i", "x"], errors.Where(e => e.ExternalCode == "TS7006").Select(e => Text(source, e.Span)));
    }

    [Theory]
    [InlineData("function f(n:number){return n===0?1:f(n-1);}console.log(f(2));", "f", DiagnosticRefusal.None, "implicitly has return type 'any' because it does not have a return type annotation")]
    [InlineData("function f(x:any){return x.y;}", "x.y", DiagnosticRefusal.OutOfProfile, "Using a value of type `any` without narrowing it")]
    public async Task ProfileError(string source, string at, DiagnosticRefusal kind, string message)
    {
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        Assert.Equal(at, Text(source, error.Span));
        Assert.True(error.Says(message));
        Assert.Equal(kind, error.Refusal);
        if (kind == DiagnosticRefusal.None)
            Assert.Equal("TS7023", error.ExternalCode);
    }

    [Theory]
    [InlineData("function present(x:string|undefined):boolean {if(x)return true;return false;} console.log(present(''), present(undefined), present('x'));", "false false true")]
    [InlineData("function f(s:string){return s.charCodeAt(0);} console.log(f('A'));", "65")]
    [InlineData("const o = { a: 1 }; console.log(Object.assign(o, [o][0]).a);", "1")]
    public async Task SupportedOperationsRun(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnIteratorWithUnknownReturnNeedsNarrowing()
    {
        const string source = "function id<T>(x:T):T{return x;}const r:IteratorResult<number,unknown>={value:1,done:true};const s:string=id(r.value);console.log(s);";
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        Assert.Equal("TS2322", error.ExternalCode);
        Assert.Equal("s", Text(source, error.Span));
        Assert.Equal("Type 'unknown' is not assignable to type 'string'.", error.Message);
    }

    [Theory]
    [InlineData("type T={a:string,b:number};function f(x:T,k:keyof T){return x[k];}console.log(f({a:'v',b:2},'c'));",
        "TS2345", "'c'", "Argument of type '\"c\"' is not assignable to parameter of type 'keyof T'.")]
    [InlineData("eval(1);", "TS2345", "1", "Argument of type 'number' is not assignable to parameter of type 'string'.")]
    [InlineData("nothingHere(1);", "TS2304", "nothingHere", "Cannot find name 'nothingHere'.")]
    public async Task CheckerError(string source, string code, string at, string message)
    {
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
        Assert.Equal(at, Text(source, error.Span));
        Assert.Equal(message, error.Message);
    }
}
