namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DeclarationDiagnosticTests
{
    // CMP-SOURCE-009(1). The typed layout supplies profile advice with the checker diagnostic.
    private static async Task<Caldril.Diagnostics.DiagnosticSnapshot> LayoutAsync(string source)
    {
        var project = new TypeScriptProject("app", [new("main.ts", source)], "main.ts", [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        return CompileDiagnostics.Check(project).Diagnostics;
    }

    [Theory]
    [InlineData("let {length = {a: 1}}: [number] = [1];", "length", "default",
        "let {length = 1}: [number] = [1]; console.log(length);")]
    [InlineData("let {x:y='x'}: {x:number} = {x:1};", "y=", "default",
        "let {x:y=0}: {x:number} = {x:1}; console.log(y);")]
    [InlineData("function f([a='x']: [number]) {return a;}", "a=", "default",
        "function f([a=1]: [number?]) {return a;} console.log(f([]));")]
    [InlineData("let {x=[true]}:{x:number[]}={x:[1]};", "true", "default",
        "let {x=[2]}:{x:number[]}={x:[1]}; console.log(x[0]);", true)]
    [InlineData("let {x=()=>false}:{x:()=>number}={x:()=>1};", "false", "default",
        "let {x=()=>2}:{x:()=>number}={x:()=>1}; console.log(x());")]
    [InlineData("let {x={a:'bad'}}:{x:{a:number}}={x:{a:1}};", "a:", "default",
        "let {x={a:2}}:{x:{a:number}}={x:{a:1}}; console.log(x.a);")]
    [InlineData("type Bad = { [K in boolean]: number };", "boolean", "key",
        "type Good = { [K in 'x']: number }; const n: Good['x'] = 1; console.log(n);")]
    [InlineData("type AB={a:'x'}; type Bad<S extends 'a'|'b'> = {[K in AB[S]]: number};", "AB[S]", "key",
        "type AB={a:'x'}; type Good<S extends keyof AB> = {[K in AB[S]]: number}; const n: Good<'a'>['x'] = 1; console.log(n);", false, true)]
    [InlineData("type Bad = { [K in 'x' as boolean]: number };", "boolean", "key",
        "type Good = { [K in 'x' as K]: number }; const obj: Good = {x:1}; console.log(obj.x);")]
    public async Task CheckBindingDefaultOrMappedKey(string invalid, string site, string advice, string valid, bool checkedIndex = false, bool invalidIndex = false)
    {
        var result = await LayoutAsync(invalid);
        var errors = result.Items.Where(d => d.IsError).ToArray();
        Assert.Equal(invalidIndex ? 2 : 1, errors.Length);
        Assert.Equal("TS2322", errors[0].ExternalCode);
        if (invalidIndex)
            Assert.Equal("TS2536", errors[1].ExternalCode);
        var error = errors[0];
        Assert.All(errors, d => Assert.Equal(error.Span, d.Span));
        Assert.Equal(invalid.IndexOf(site, StringComparison.Ordinal), error.Span.Start);
        Assert.Contains(error.Notes, note => note.Message.Contains(advice, StringComparison.Ordinal));
        var run = checkedIndex
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, valid)
            : await Toolchain.RunLevel4Async(valid);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("1\n", run.StandardOutput);
    }

    // Check declarations
    // even if no expression needs their type or their implementation.
    [Theory]
    [InlineData("TS1015", "class C{m(x?=0){}}", "class C{m(x=0){}}")]
    [InlineData("TS1029", "class C{static protected m(){}}", "class C{protected static m(){}}")]
    [InlineData("TS1030", "export export class C{}", "export class C{}")]
    [InlineData("TS1042", "async namespace M{}", "namespace M{}")]
    [InlineData("TS1044", "protected namespace M{}", "namespace M{}")]
    [InlineData("TS1048", "class C{m(...x:number[]=[]){}}", "class C{m(...x:number[]){}}")]
    [InlineData("TS1054", "class C{get x(a:number){return a;}}", "class C{get x(){return 1;}}")]
    [InlineData("TS1070", "interface I{public x:number}", "interface I{x:number}")]
    [InlineData("TS1071", "interface I{public [k:string]:number}", "interface I{[k:string]:number}")]
    [InlineData("TS1092", "class C{constructor<T>(){}}", "class C<T>{constructor(){}}")]
    [InlineData("TS1093", "class C{constructor():number{}}", "class C{constructor(){}}")]
    [InlineData("TS1094", "class C{get x<T>(){return 1;}}", "class C{get x(){return 1;}}")]
    [InlineData("TS1096", "interface I{[]:number}", "interface I{[k:string]:number}")]
    [InlineData("TS1155", "const x:number;", "const x:number=1;")]
    [InlineData("TS1156", "if(true) type X=number;", "if(true){type X=number;}")]
    [InlineData("TS1169", "interface I{['a'+'b']():void}", "interface I{ab():void}")]
    [InlineData("TS1172", "interface A{} interface B{} interface C extends A extends B{}", "interface A{} interface B{} interface C extends A,B{}")]
    [InlineData("TS1176", "interface A{} interface B implements A{}", "interface A{} interface B extends A{}")]
    [InlineData("TS1184", "label: export const x=1;", "export const x=1;")]
    [InlineData("TS1225", "function f(x:string):y is string{return true;}", "function f(x:string):x is string{return true;}")]
    [InlineData("TS1243", "abstract class C{private abstract m():void;}", "abstract class C{protected abstract m():void;}")]
    [InlineData("TS1245", "abstract class C{abstract m(){}}", "abstract class C{abstract m():void;}")]
    [InlineData("TS1246", "interface I{x:number=1}", "interface I{x:number}")]
    [InlineData("TS1267", "abstract class C{abstract x=1;}", "abstract class C{abstract x:number;}")]
    [InlineData("TS1268", "interface I{[k:boolean]:number}", "interface I{[k:string]:number}")]
    [InlineData("TS1317", "class C{constructor(public ...x:string[]){}}", "class C{constructor(public x:string[]){}}")]
    [InlineData("TS1337", "type I<T extends string>={[k:T]:string};", "type I<T extends string>={[k in T]:string};")]
    [InlineData("TS1341", "class C{get constructor(){return 0;}}", "class C{get x(){return 0;}}")]
    [InlineData("TS1368", "class C{*constructor(){}}", "class C{constructor(){}}")]
    [InlineData("TS2300", "interface I<T,T>{}", "interface I<T,U>{}")]
    [InlineData("TS2304", "interface I{x:Missing}", "interface I{x:number}")]
    [InlineData("TS2310", "interface I extends I{}", "interface A{} interface I extends A{}")]
    [InlineData("TS2314", "interface I<T>{} interface J extends I{}", "interface I<T>{} interface J extends I<number>{}")]
    [InlineData("TS2320", "interface A{x:string} interface B{x:number} interface C extends A,B{}", "interface A{x:string} interface B{x:string} interface C extends A,B{}")]
    [InlineData("TS2339", "type T={x:number}['y'];", "type T={x:number}['x'];")]
    [InlineData("TS2370", "interface I{m(...x:number):void}", "interface I{m(...x:number[]):void}")]
    [InlineData("TS2371", "interface I{m(x:number=1):void}", "interface I{m(x:number):void}")]
    [InlineData("TS2374", "interface I{[x:string]:number;[y:string]:number}", "interface I{[x:string]:number}")]
    [InlineData("TS2378", "class C{get x(){}}", "class C{get x(){return 1;}}")]
    [InlineData("TS2385", "class C{public constructor(x:number);protected constructor(x:number){}}", "class C{public constructor(x:number);public constructor(x:number){}}")]
    [InlineData("TS2395", "export interface I{} interface I{}", "export interface I{} export interface I{}")]
    [InlineData("TS2398", "class C{constructor(public constructor:string){}}", "class C{constructor(public name:string){}}")]
    [InlineData("TS2411", "interface I{[k:string]:number;x:string}", "interface I{[k:string]:number;x:number}")]
    [InlineData("TS2413", "interface I{[k:string]:number;[k:number]:string}", "interface I{[k:string]:number;[k:number]:number}")]
    [InlineData("TS2414", "class number{}", "class C{}")]
    [InlineData("TS2417", "class A{static m(){return 1;}} class B extends A{static override m(){return 'x';}}", "class A{static m(){return 1;}} class B extends A{static override m(){return 2;}}")]
    [InlineData("TS2427", "interface number{}", "interface N{}")]
    [InlineData("TS2428", "interface I<T>{} interface I<U>{}", "interface I<T>{} interface I<T>{}")]
    [InlineData("TS2430", "interface A{x:number} interface B extends A{x:string}", "interface A{x:number} interface B extends A{x:1}")]
    [InlineData("TS2431", "enum number{}", "enum N{A}")]
    [InlineData("TS2457", "type undefined=string;", "type S=string;")]
    [InlineData("TS2480", "const let=1;", "const x=1;")]
    [InlineData("TS2499", "class A{} interface I extends (typeof A){}", "class A{} interface I extends A{}")]
    [InlineData("TS2552", "namespace Foo{export default foo;}", "namespace Foo{export const x=1;}")]
    [InlineData("TS2717", "interface I{x:number} interface I{x:string}", "interface I{x:number} interface I{x:number}")]
    [InlineData("TS2741", "interface A{x:number} interface B extends A{ } class C{} class D<T extends A>{} class E extends D<C>{}", "interface A{x:number} class C{x=1;} class D<T extends A>{} class E extends D<C>{}")]
    [InlineData("TS2808", "class C{private get x(){return 1;} public set x(v:number){}}", "class C{public get x(){return 1;} private set x(v:number){}}")]
    [InlineData("TS2838", "type X<T>=T extends {a:infer U extends string,b:infer U extends number}?U:never;", "type X<T>=T extends {a:infer U extends string,b:infer U extends string}?U:never;")]
    [InlineData("TS1182", "let {};", "let {}={x:1};")]
    [InlineData("TS2526", "class C{constructor(x:this){}}", "class C{constructor(x:C){}}")]
    [InlineData("TS2536", "type Bad<T, K> = T[K];", "type Good<T, K extends keyof T> = T[K];")]
    [InlineData("TS2335", "class C{m(){return super.x;}}", "class A{x(){return 1;}} class C extends A{m(){return super.x();}}")]
    public async Task CheckDeclaration(string code, string invalid, string valid)
    {
        var result = await Toolchain.CompileAsync(invalid);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.ExternalCode == code);
        AssertNoInternalError(result);
        await CheckControl(valid);
    }

    [Fact]
    public async Task UnconstrainedIndexSuggestsKeyof()
    {
        var result = await LayoutAsync("type Bad<T, K> = T[K];");
        var error = Assert.Single(result.Items, d => d.IsError && d.ExternalCode == "TS2536");
        Assert.Contains(error.Notes, n => n.Message.Contains("'K extends keyof T'"));
        var literal = await LayoutAsync("interface P{a:number} type Bad = P['b'];");
        Assert.DoesNotContain(literal.Items.SelectMany(d => d.Notes), n => n.Message.Contains("extends keyof"));
        await CheckControl("type Good<T, K extends keyof T> = T[K];");
    }

    [Theory]
    [InlineData("class A{m(){return 1;}} class B extends A{f(){return super['m']();}}")]
    [InlineData("class A{get m(){return ()=>1;}} class B extends A{f(){return super.m();}}")]
    public async Task BaseCallsCanUseAConstantKeyOrAGetter(string source)
    {
        var run = await Toolchain.RunLevel4Async(source + " console.log(new B().f());");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("for(var i=0;i<1;i++){}", "A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.", "for(let i=0;i<1;i++){}")]
    [InlineData("throw\na;", "Line break not permitted here.", "throw new Error('x');")]
    [InlineData("namespace N{export * from A;}", "String literal expected.", "namespace N{export const a=1;}")]
    [InlineData("class A{} interface A{m():void} class B extends A{f(){super.m();}}", "Adding 'm' to a class through an interface is not in Caldril at level 4. Implement the member in the class or give the interface another name.", "class A{m(){}} class B extends A{f(){super.m();}}")]
    [InlineData("class A{static x=1;} class B extends A{static f=function(){return super.x;};}", "derived class", "class A{static x=1;} class B extends A{static f=function(){return A.x;};}")]
    [InlineData("class A{} class B extends A{m(){super();}}", "constructor", "class A{} class B extends A{constructor(){super();}}")]
    [InlineData("class A{} interface A{m():void} new A().m();", "Adding 'm' to a class through an interface is not in Caldril at level 4. Implement the member in the class or give the interface another name.", "class A{m(){}} new A().m();")]
    [InlineData("class A{} interface A{x:number} console.log(new A().x);", "Adding 'x' to a class through an interface is not in Caldril at level 4. Implement the member in the class or give the interface another name.", "class A{x=1;} console.log(new A().x);")]
    public async Task RefuseBeforeLowering(string invalid, string reason, string valid)
    {
        var result = await Toolchain.CompileAsync(invalid);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.Message.Contains(reason));
        AssertNoInternalError(result);
        await CheckControl(valid);
    }

    [Fact]
    public async Task IndependentGetterMistakesShareTheMemberSpan()
    {
        var getter = await Toolchain.CompileAsync("class A{get m(x:number){}}");
        Assert.Null(getter.Image);
        var errors = getter.Diagnostics.Items.Where(d => d.IsError).ToArray();
        Assert.Equal(["TS1054", "TS2378"], errors.Select(d => d.ExternalCode));
        Assert.All(errors, d => Assert.Equal((12, 1), (d.Span.Start, d.Span.Length)));
    }

    [Fact]
    public async Task CharCodeAtReadsAUnit()
    {
        var property = await Toolchain.RunLevel4Async("console.log('a'.charCodeAt(0));");
        Assert.Equal((0, "97\n"), (property.ExitCode, property.StandardOutput));
    }

    [Fact]
    public async Task MissingHostNameKeepsProfileAdvice()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, "console.log(document.title);");
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.IsError);
        Assert.Equal("Ambient document access is not in Caldril at level 2. Pass page data as text or use a declared page service.", error.Message);
        Assert.DoesNotContain(error.Notes, n => n.Message.Contains("compiler option"));
        await CheckControl("const document={title:'local'};console.log(document.title);");
    }

    [Fact]
    public async Task CatchPatternKeepsNarrowingAdvice()
    {
        var result = await CompileDiagnostics.CheckAsync("try{}catch({message}){}");
        var error = Assert.Single(result.Items, d => d.IsError);
        Assert.Equal("TS2339", error.ExternalCode);
        Assert.Contains(error.Notes, n => n.Message.Contains("Give it a name and test it"));
        await CheckControl("try{}catch(e){if(e instanceof Error) console.log(e.message);}");
    }

    private static void AssertNoInternalError(TypeScriptCompilation result) =>
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error"));

    private static async Task CheckControl(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
    }
}
