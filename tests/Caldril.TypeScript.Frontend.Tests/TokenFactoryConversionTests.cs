namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TokenFactoryConversionTests
{
    private const string Library = """
        interface Mailer { send(to: string): string; }
        class Token<T> {
          value: T;
          constructor(value: T) { this.value = value; }
        }
        function register<T>(token: Token<T>, make: () => T): T {
          token.value = make();
          return token.value;
        }
        const token = new Token<Mailer>({ send(to) { return "old " + to; } });
        """;

    [Fact]
    public async Task TokenFixesRepresentationForFreshFactoryResult()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Library + """

            const prefix = "to ";
            const result = register(token, () => ({ send: (to) => prefix + to }));
            console.log(`${result.send("A")} ${token.value.send("B")} ${token.value === result}`);
            """, nameof(TokenFixesRepresentationForFreshFactoryResult));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("to A to B true\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("result.send")]
    [InlineData("result['send']")]
    public async Task FactoryResultKeepsItsMethodSlot(string target)
    {
        var compilation = await Toolchain.CompileAsync(Library + """

            const result = register<Mailer>(token, () => ({ send: (to) => "to " + to }));
            """ + $"\n{target} = (to) => to;");
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Message == "Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.");
    }

    [Fact]
    public async Task GenericStructuralMethodDispatchesOverridesAndCanIgnoreThis()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Resolver { resolve<T>(left: T, right: T): T; }
            class First { resolve<T>(a: T, b: T): T { return a; } }
            class Last extends First { override resolve<U>(a: U, b: U): U { return b; } }
            function read(resolver: Resolver): void {
              console.log(resolver.resolve(1, 2));
              const { resolve } = resolver;
              console.log(resolve<string>("a", "b"));
            }
            read(new First());
            read(new Last());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1\na\n2\nb\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task GenericLiteralMethodCapturesThisAndAppliesItsBound()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Reader { prefix:string; read<T extends {name:string}>(v:T): string; }
            const reader: Reader = {
              prefix: "#",
              read<U extends {name:string}>(v:U): string { return this.prefix + v.name; }
            };
            class Named { name = "box"; }
            console.log(reader.read(new Named()));
            console.log(reader.read === reader.read);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("#box\ntrue\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task StructuralMethodCannotStrengthenTheStoredConstraint()
    {
        var compilation = await Toolchain.CompileAsync("""
            interface Wide { pick<T extends string>(x:T): string; }
            class Narrow { pick<T extends "x">(x:T): string { return x; } }
            function run(w:Wide): string { return w.pick("y"); }
            console.log(run(new Narrow()));
            """);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Message.Contains("constraint") || d.Message.Contains("not assignable"));
    }

    [Fact]
    public async Task GenericMethodInvokesTheDeclaredNullableResultAbi()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Maybe { get<T>(v:T, keep:boolean):T | undefined; }
            class Impl { get<T>(v:T, keep:boolean):T | undefined { return keep ? v : undefined; } }
            function use(m:Maybe):void {
              console.log(`${m.get("ok",true) ?? "no"} ${m.get(1,false) ?? 2}`);
            }
            use(new Impl());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("ok 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task OptionalGenericMethodSkipsTheAbsentCall()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Reader { echo?<T>(value:T):T; }
            class Present { echo<T>(value:T):T { return value; } }
            let calls = 0;
            function next():number { calls++; return calls; }
            function read(r:Reader):void { console.log(r.echo?.(next()) ?? 9); }
            const absent:Reader = {};
            read(absent);
            read(new Present());
            console.log(calls);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("9\n1\n1\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task LinkedStructuralMethodUsesItsProvidersBoundReceiver()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Resolvers", [], ("resolver.ts", """
            export interface Resolver { pick<T>(a:T,b:T):T; }
            class Last { pick<T>(a:T,b:T):T { return b; } }
            export function resolver():Resolver { return new Last(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { resolver } from "Resolvers/resolver.ts";
            const r = resolver();
            console.log(r.pick(1,2));
            console.log(r.pick("a","b"));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2\nb\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AStoredPropertyImplementsATokensMethod()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            const value = { send: (to: string) => "to " + to };
            console.log(register<Mailer>(token, () => value).send("C"));
            """, nameof(AStoredPropertyImplementsATokensMethod));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("to C\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
