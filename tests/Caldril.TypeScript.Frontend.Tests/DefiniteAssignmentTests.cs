using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Level 3 tests definite assignment at the read. Level 4 refuses an unproved read.
public sealed class DefiniteAssignmentTests
{
    [Theory]
    // Fields: set by a method, by other code, in a compound write, and through a generic class.
    [InlineData("""
        class Robot { name!: string; n!: number; on!: boolean; reset(): void { this.name = "R2"; this.n = 1; this.on = true; } }
        const r = new Robot();
        r.reset(); r.n += 2; r.n++;
        console.log(r.name, r.n, r.on);
        class Box<T> { v!: T; set(v: T): this { this.v = v; return this; } get(): T { return this.v; } }
        console.log(new Box<number>().set(4).get(), new Box<string | undefined>().set(undefined).get());
        """, "R2 4 true\n4 undefined\n")]
    // Inherited, private, accessor, view and destructured fields, and zero values that were written.
    [InlineData("""
        interface Named { name: string }
        class A { name!: string; #p!: number; accessor q!: number; init(): void { this.name = ""; this.#p = 0; this.q = 0; } p(): number { return this.#p; } }
        class B extends A { constructor() { super(); this.init(); } }
        const b = new B(), v: Named = b, { name } = b;
        v.name = v.name + "x";
        console.log(b.name, name === "", b.p(), b.q, { ...v }.name);
        const o = new A(); o.name = "o";
        const { name: on } = o, held = { a: o.name };
        console.log(on, held.a);
        class D extends A { override name = "d"; }
        console.log(new D().name);
        """, "x true 0 0 x\no o\nd\n")]
    // Local variables, with and without a closure, in a loop and in a generator.
    [InlineData("""
        function f(a: boolean): number { let x!: number; if (a) x = 5; else x = 6; x += 1; return x; }
        function g(): number { let x!: number; const set = () => { x = 3; }; set(); const get = () => x * 2; return get() + x; }
        function h(): string { let s = ""; for (const i of [1, 2]) { let x!: number; const w = () => { x = i; }; w(); s += x; } return s; }
        function* k() { let x!: number; yield 1; x = 2; yield x; x++; yield x; }
        async function l(): Promise<number> { let x!: number; await Promise.resolve(); x = 8; await Promise.resolve(); return x; }
        console.log(f(true), f(false), g(), h(), [...k()].join());
        void l().then(x => console.log(x));
        """, "6 7 9 12 1,2,3\n8\n")]
    // The common Promise form, a type parameter, and a type that holds undefined.
    [InlineData("""
        let resolve!: (n: number) => void;
        const p = new Promise<number>(r => { resolve = n => r(n); });
        resolve(7);
        void p.then(n => console.log(n));
        function id<T>(v: T): T { let x!: T; const set = () => { x = v; }; set(); return x; }
        let u!: string | undefined;
        function setU(): void { u = undefined; }
        setU();
        console.log(id(1), id("a"), u);
        """, "1 a undefined\n7\n")]
    // Namespace variables, and a local object that shares the variable with its function.
    [InlineData("""
        namespace N { export let x!: number; let y!: string; export function set(): void { x = 1; y = "y"; } export function get(): string { return y + x; } }
        N.set(); N.x += 1;
        console.log(N.get(), N.x);
        function f(): number {
            let x!: number;
            const c = { k: 7, get(): number { return x; }, set(): void { x = 4; }, more(): () => number { return () => ++x; } };
            c.set();
            return c.get() + c.more()() + x + c.k;
        }
        console.log(f());
        """, "y2 2\n21\n")]
    // Module variables read by the file's functions and its top-level code; objects with `op=`.
    [InlineData("""
        class C { n = 1; }
        let c!: C, count!: number;
        function init(): void { c = new C(); count = 0; }
        init();
        c.n += 4; count++; count += 2;
        function show(): string { return c.n + ":" + count; }
        console.log(show(), c.n, count);
        """, "5:3 5 3\n")]
    public async Task AWrittenBindingReadsItsValue(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
        Assert.Equal(0, run.ExitCode);
    }

    [Theory]
    [InlineData("class C { x!: number; }\nconsole.log(new C().x);", "NullDeref: main.ts:2:13: FirstValue of x")]
    [InlineData("class C { x!: string; }\nconst c = new C();\nconsole.log(c.x.length);", "NullDeref: main.ts:3:13: FirstValue of x")]
    [InlineData("class C { x!: number; }\nconst c = new C();\nc.x += 1;", "NullDeref: main.ts:3:1: FirstValue of x")]
    [InlineData("class C { x!: number; constructor(b: boolean) { if (b) this.x = 1; } }\nnew C(true).x;\nconsole.log(new C(false).x);", "NullDeref: main.ts:3:13: FirstValue of x")]
    [InlineData("class C { x!: number; constructor() { console.log(this.x); this.x = 1; } }\nnew C();", "NullDeref: main.ts:1:51: FirstValue of x")]
    [InlineData("class C { #x!: number; get(): number { return this.#x; } }\nnew C().get();", "NullDeref: main.ts:1:47: FirstValue of C.#x")]
    [InlineData("class C { accessor x!: number; }\nconsole.log(new C().x);", "NullDeref: main.ts/C.Getter.x: FirstValue of x")]
    [InlineData("class C<T> { x!: T; }\nconsole.log(new C<number>().x * 2);", "TypeMismatch: main.ts:2:13: expected Number")]
    [InlineData("class B { x!: number; }\nclass C extends B { get(): number { return this.x; } }\nnew C().get();", "NullDeref: main.ts:2:44: FirstValue of x")]
    [InlineData("interface I { x: number }\nclass C { x!: number; }\nconst i: I = new C();\nconsole.log(i.x);", "NullDeref: main.ts:3:7: FirstValue of x")]
    [InlineData("class C { x!: number; }\nconst { x } = new C();", "NullDeref: main.ts:2:9: FirstValue of x")]
    // A receiver that is assigned again is another object.
    [InlineData("class C { x!: number; }\nfunction f(c: C): number { c.x = 1; c = new C(); return c.x; }\nf(new C());", "NullDeref: main.ts:2:57: FirstValue of x")]
    [InlineData("let x!: number;\nconsole.log(x);", "NullDeref: main.ts:2:13: FirstValue of x")]
    [InlineData("let x!: number;\nfunction f(): number { return x; }\nf();", "NullDeref: main.ts:2:31: 'x' is read before it is assigned (FirstValue)")]
    [InlineData("let x!: number;\nfunction f(): void { x++; }\nf();", "NullDeref: main.ts:2:22: 'x' is read before it is assigned (FirstValue)")]
    [InlineData("function f(b: boolean): number {\n  let x!: number;\n  if (b) x = 1;\n  return x;\n}\nf(true);\nf(false);", "NullDeref: main.ts:4:10: FirstValue of x")]
    [InlineData("function f(): number {\n  let x!: number;\n  const g = () => x;\n  return g();\n}\nf();", "NullDeref: main.ts:3:19: FirstValue of x")]
    [InlineData("function f(): string {\n  let x!: string;\n  function g(): string { return (() => x)(); }\n  return g();\n}\nf();", "NullDeref: main.ts:3:40: FirstValue of x")]
    [InlineData("class C { x!: number; }\nfunction f(): void { new C().x; }\nf();", "NullDeref: main.ts:2:22: FirstValue of x")]
    [InlineData("function f(): number {\n  let x!: number;\n  const c = { get(): number { return x; } };\n  return c.get();\n}\nf();", "NullDeref: main.ts:3:38: FirstValue of x")]
    [InlineData("namespace N { export let x!: number; }\nconsole.log(N.x);", "NullDeref: main.ts:2:13: 'x' is read before it is assigned (FirstValue)")]
    [InlineData("namespace N { let x!: number; export function get(): number { return x; } }\nN.get();", "NullDeref: main.ts:1:70: 'x' is read before it is assigned (FirstValue)")]
    // Each turn of a loop has a variable of its own.
    [InlineData("for (const i of [1, 2]) {\n  let x!: number;\n  if (i === 1) x = i;\n  x + 1;\n}", "NullDeref: main.ts:4:3: FirstValue of x")]
    [InlineData("function* g() {\n  let x!: number;\n  yield 1;\n  yield x;\n}\n[...g()];", "NullDeref: main.ts:4:9: FirstValue of x")]
    public async Task AReadBeforeTheFirstWriteTraps(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: expected.Split(':')[0]);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("trap " + expected, run.StandardError.Split('\n')[0].TrimEnd());
    }

    // CMP-HIL-005(4). An absent value may be observed when its type includes undefined.
    [Theory]
    [InlineData("class C { x!: string | undefined; }\nconsole.log(new C().x);", "undefined")]
    [InlineData("class C { x!: unknown; constructor() { } }\nconsole.log(new C().x === 1);", "false")]
    [InlineData("let x!: string | undefined;\nfunction f(): boolean { return x === undefined; }\nconsole.log(f());", "true")]
    public async Task AnUnwrittenBindingCanRepresentUndefined(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task DisplayOfAnErasedUnsetFieldAtLevelThree()
    {
        const string source = "class C<T> { x!: T; }\nconsole.log(new C<number>().x);";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, "undefined\n"), (run.ExitCode, run.StandardOutput));
        Assert.False((await Toolchain.CompileAsync(source)).Succeeded);
    }

    // A field its constructor assigns on every path is an ordinary field: `!` adds no flag.
    [Fact]
    public async Task AFieldTheConstructorAssignsHasNoFlag()
    {
        Assert.Equal(1, await FieldsAsync("constructor(b: boolean) { if (b) this.x = 1; else this.x = 2; }"));
        Assert.Equal(2, await FieldsAsync("constructor(b: boolean) { if (b) this.x = 1; }"));
        Assert.Equal(2, await FieldsAsync("constructor(b: boolean) { console.log(this.x); this.x = 2; }"));
        Assert.Equal(2, await FieldsAsync("constructor(b: boolean) { if (b) this.x = 1; else if (b) this.x = 2; }"));

        static async Task<int> FieldsAsync(string constructor)
        {
            var run = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, "class C { x!: number; " + constructor + " }\nconsole.log(new C(true).x);");
            Assert.True(run.Succeeded, string.Join("\n", run.Diagnostics.Items.Select(static d => d.Message)));
            return run.Image!.TypeLayouts.Single(pair => run.Image.Types[pair.Key] is ModuleTypeIdentity.Nominal { Name: "C" }).Value.Fields.Length;
        }
    }

    [Fact]
    public async Task BothConstructorBranchesStoreTheirValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class C {
                x!: number;
                y!: number;
                constructor(b: boolean, n: number) {
                    if (b) { this.x = n; this.y = 2; }
                    else { this.y = n; this.x = 3; }
                }
            }
            const a = new C(true, 1), b = new C(false, 4);
            console.log(a.x, a.y, b.x, b.y);
            """);
        Assert.Equal((0, "1 2 3 4\n"), (run.ExitCode, run.StandardOutput));
    }

    // Another file and another project read through the same check.
    [Fact]
    public async Task AnotherProjectsReadIsChecked()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Unset", [], ("lib.ts", """
            export let port!: number;
            export function open(): void { port = 80; }
            export class Conn { id!: number; }
            """));
        var written = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { port, open, Conn } from "Unset/lib.ts";
            open();
            const c = new Conn();
            c.id = 3;
            console.log(port, c.id);
            """)]);
        Assert.Equal("", written.StandardError);
        Assert.Equal("80 3\n", written.StandardOutput);
        var field = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Conn } from "Unset/lib.ts";
            console.log(new Conn().id);
            """)], expectedTrap: "NullDeref");
        Assert.Contains("trap NullDeref: app.ts:2:13: FirstValue of id", field.StandardError, StringComparison.Ordinal);
        var variable = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { port } from "Unset/lib.ts";
            console.log(port);
            """)], expectedTrap: "NullDeref");
        Assert.Contains("'port' is read before it is assigned (", variable.StandardError, StringComparison.Ordinal);
    }
}
