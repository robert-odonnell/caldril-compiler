namespace Caldril.TypeScript.Frontend.Tests;

// Check conversion order, explicit calls through views and implicit conversions of
// objects with a known text method.
public sealed class ObjectTextTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // A class's toString() and an override of it, written by a template and by String(), through
    // a base-class reference: the call dispatches, so the override is called.
    [Fact]
    public async Task ATemplateCallsTheDeclaredToStringAndAnOverrideIsCalled()
    {
        var output = await RunAsync("""
            class Shape {
              constructor(readonly name: string) {}
              toString(): string {
                return `shape ${this.name}`;
              }
            }
            class Circle extends Shape {
              constructor(readonly r: number) {
                super("circle");
              }
              override toString(): string {
                return `circle r=${this.r} (${super.toString()})`;
              }
            }
            class Dot extends Circle {
              constructor() {
                super(0);
              }
            }
            const shapes: Shape[] = [new Shape("blob"), new Circle(2), new Dot()];
            for (const s of shapes) console.log(`[${s}] ${String(s)}`);
            const c = new Circle(1.5);
            console.log(`${c}`.length + " " + (String(c) === `${c}`));
            """);
        Assert.Equal("[shape blob] shape blob\n[circle r=2 (shape circle)] circle r=2 (shape circle)\n" +
            "[circle r=0 (shape circle)] circle r=0 (shape circle)\n27 true\n", output);
    }

    // An interface or type literal that declares toString(): a class's object viewed through it
    // calls its own method, and an object literal's method or function-typed property is called.
    [Fact]
    public async Task AViewsToStringIsCalledThroughTheView()
    {
        var output = await RunAsync("""
            interface Named {
              toString(): string;
            }
            type Labelled = { label: string; toString: () => string };
            class Planet implements Named {
              constructor(private readonly title: string) {}
              toString(): string {
                return `planet ${this.title}`;
              }
            }
            const named: Named[] = [new Planet("mars"), new Planet("venus")];
            for (const n of named) console.log(`<${n.toString()}>`);
            const l: Labelled = { label: "x", toString: () => "labelled" };
            console.log(`${l.toString()} ${String(l)}`);
            """);
        Assert.Equal("<planet mars>\n<planet venus>\nlabelled labelled\n", output);
    }

    // The absent value writes `undefined`, and the call is made only on a present object; a
    // union writes each member by its own rule: a number as a number, a string as itself, an
    // object through its toString().
    [Fact]
    public async Task TheAbsentValueAndUnionsAreWrittenMemberByMember()
    {
        var output = await RunAsync("""
            class Money {
              constructor(readonly cents: number) {}
              toString(): string {
                return `$${(this.cents / 100).toFixed(2)}`;
              }
            }
            class Note {
              toString(): string {
                return "a note";
              }
            }
            let calls = 0;
            class Counted {
              toString(): string {
                calls++;
                return "counted";
              }
            }
            function show(maybe: Money | undefined): void {
              console.log(`${maybe === undefined ? "undefined" : maybe.toString()} ${String(maybe)}`);
            }
            show(undefined);
            show(new Money(1999));
            const mixed: (number | string | Money | Note)[] = [3, "three", new Money(300), new Note()];
            console.log(mixed.map((m) => typeof m === "object" ? m.toString() : String(m)).join(" / "));
            let none: Counted | undefined;
            console.log(`${String(none)} ${String(none)} ${calls}`);
            """);
        Assert.Equal("undefined undefined\n$19.99 $19.99\n3 / three / $3.00 / a note\nundefined undefined 0\n", output);
    }

    // Each substitution is evaluated once, left to right, and its toString() called once.
    [Fact]
    public async Task EachSubstitutionIsEvaluatedOnceLeftToRight()
    {
        var output = await RunAsync("""
            const log: string[] = [];
            let made = 0;
            class Tick {
              constructor(readonly n: number) {}
              toString(): string {
                log.push(`text ${this.n}`);
                return `t${this.n}`;
              }
            }
            function next(): Tick {
              made++;
              log.push(`made ${made}`);
              return new Tick(made);
            }
            const line = `${next()}-${next()}-${next()}`;
            console.log(line);
            console.log(log.join(", "));
            """);
        Assert.Equal("t1-t2-t3\nmade 1, text 1, made 2, text 2, made 3, text 3\n", output);
    }

    // A generic class's toString(), at its instantiation, and a type parameter whose constraint
    // declares one, including a type argument forwarded through another generic function.
    [Fact]
    public async Task AGenericClassesToStringIsCalledAtItsInstantiation()
    {
        var output = await RunAsync("""
            interface Showable {
              toString(): string;
            }
            class Stack<T> {
              private items: T[] = [];
              push(item: T): void {
                this.items.push(item);
              }
              toString(): string {
                return `Stack(${this.items.length})`;
              }
            }
            class Tag implements Showable {
              constructor(readonly t: string) {}
              toString(): string {
                return `#${this.t}`;
              }
            }
            function show<T extends Showable>(value: T): string {
              return `[${value.toString()}]`;
            }
            function forward<U extends Showable>(value: U): string { return show(value); }
            const s = new Stack<number>();
            s.push(1);
            s.push(2);
            console.log(`${s} ${String(new Stack<string>())}`);
            console.log(forward(new Tag("ts")));
            class Base { toString<T extends number>(): string { return "base"; } }
            class Derived extends Base { override toString<T extends number>(): string { return "derived"; } }
            function text(b: Base): string { return String(b); }
            class DefaultText { toString<T = number>(): string { return "default"; } }
            class P { toString<T>(): string { return "p"; } }
            console.log(text(new Derived()) + " " + String(new DefaultText()) + " " + String(new P()));
            """);
        Assert.Equal("Stack(2) Stack(0)\n[#ts]\nderived default p\n", output);
    }

    // Error declares toString(): its name, ": " and its message, the name alone for an empty
    // message; a subclass inherits it, may override it, and may call it through `super`.
    [Fact]
    public async Task AnErrorsTextIsItsNameAndMessage()
    {
        var output = await RunAsync("""
            class ParseError extends Error {
              constructor(readonly line: number, message: string) {
                super(message);
                this.name = "ParseError";
              }
              override toString(): string {
                return `${super.toString()} at line ${this.line}`;
              }
            }
            class Quiet extends Error {}
            console.log(`${new Error("x").toString()}|${new Error().toString()}|${new TypeError("t").toString()}|${new RangeError("r").toString()}`);
            console.log(String(new Quiet("q")) + " " + new Quiet("q").toString());
            try {
              throw new ParseError(3, "unexpected token");
            } catch (e) {
              if (e instanceof Error) console.log(`caught ${String(e)} ${e.toString()}`);
            }
            const unnamed = new Error("only the message");
            unnamed.name = "";
            console.log(`${unnamed.toString()}`);
            """);
        Assert.Equal("Error: x|Error|TypeError: t|RangeError: r\nError: q Error: q\n" +
            "caught ParseError: unexpected token at line 3 ParseError: unexpected token at line 3\nonly the message\n", output);
    }

    // An Error's toString() through a view that declares one, through a union with primitives,
    // and called directly, an override taking over in each.
    [Fact]
    public async Task AnErrorsToStringDispatchesThroughViewsAndUnions()
    {
        var output = await RunAsync("""
            interface Describable {
              toString(): string;
            }
            class Oops extends Error {
              constructor(readonly code: number) {
                super("oops");
              }
            }
            class Loud extends Error {
              override toString(): string {
                return `LOUD ${this.message}`;
              }
            }
            const ds: Describable[] = [new Error("base"), new Oops(1), new Loud("x")];
            for (const d of ds) console.log(d.toString());
            function show(x: Error | string | number): string {
              return `<${typeof x === "object" ? x.toString() : String(x)}>`;
            }
            console.log(show(new RangeError("r")) + show("s") + show(3));
            const err: Error = new Loud("y");
            console.log(err.toString());
            console.log(`${new Oops(2).toString()}`);
            """);
        Assert.Equal("Error: base\nError: oops\nLOUD x\n<RangeError: r><s><3>\nLOUD y\nError: oops\n", output);
    }

    [Fact]
    public async Task CallablePropertiesAndUnionViewsUseTheirDeclaredMembers()
    {
        var output = await RunAsync("""
            class Field {
              toString = (): string => "field";
            }
            class Getter {
              get toString(): () => string { return () => "getter"; }
            }
            interface Left { left: number; toString(): string; }
            interface Right { right: number; toString(): string; }
            class L implements Left {
              left = 1;
              toString(): string { return "left"; }
            }
            class R implements Right {
              right = 2;
              toString(): string { return "right"; }
            }
            function show(x: Left | Right | number): string { return String(x); }
            const left: Left = new L();
            const right: Right = new R();
            console.log(`${new Field().toString()} ${new Getter().toString()} ${show(left)} ${show(right)} ${show(3)}`);
            """);
        Assert.Equal("field getter left right 3\n", output);
    }

    [Fact]
    public async Task AnImplicitCallSuppliesDefaultsAndAnEmptyRestArray()
    {
        var output = await RunAsync("""
            class Label {
              toString(prefix = "label", ...items: number[]): string { return prefix + items.length; }
            }
            console.log(`${new Label()} ${String(new Label())}`);
            """);
        Assert.Equal("label0 label0\n", output);
    }

    [Fact]
    public async Task AnotherProjectsTextMethodUsesItsExportedSlot()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Labels", [], ("labels.ts", """
            export class Label { toString(): string { return "base"; } }
            class Special extends Label { override toString(): string { return "special"; } }
            export function label(): Label { return new Special(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { label } from "Labels/labels.ts";
            console.log(`${label().toString()} ${label().toString()}`);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("special special\n", run.StandardOutput);
    }

    // spec: VM-LOAD-018(5)
    [Fact]
    public async Task AnImplicitTextCallOrdersModuleInitialization()
    {
        (string, string)[] Files(string second) =>
            [("common.ts", "export class C { toString(): string { console.log(1); return 'c'; } } export const obj = new C();"),
            ("first.ts", "import { obj } from './common.ts'; export const text = `${obj}`;"),
            ("second.ts", second),
            ("app.ts", "import './first.ts'; import './second.ts';")];
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", Files("import './first.ts'; console.log(2);"));
        Assert.Equal((0, "1\n2\n"), (run.ExitCode, run.StandardOutput));
        // The text call is an effect, so the two files need an order of their own.
        var unordered = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [], Files("console.log(2);"));
        Assert.Null(unordered.Image);
        Assert.Contains("'first.ts' and 'second.ts' both do something when they are loaded, and neither imports the other",
            Assert.Single(unordered.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task JoinCallsEachMethodAfterEvaluatingTheSeparator()
    {
        var output = await RunAsync("""
            let calls = "";
            class A { toString(): string { calls += "a"; return "A"; } }
            class B extends A { override toString(): string { calls += "b"; return "B"; } }
            interface Textual { toString(): string; }
            function show<T extends Textual>(xs: T[]): string { return xs.join("|"); }
            function separator(): string { calls += "s"; return "-"; }
            const xs: A[] = [new B(), new A()];
            console.log(xs.join(separator()) + " " + calls);
            console.log(show(xs) + " " + calls);
            const labels: { toString: () => string }[] = [{toString: () => "label"}];
            console.log(labels.join());
            """);
        Assert.Equal("B-A sba\nB|A sbaba\nlabel\n", output);
    }

    [Fact]
    public async Task JoinReadsEachElementWhenItReachesItsIndex()
    {
        var output = await RunAsync("""
            interface Label { toString: () => string; }
            const xs: Label[] = [
                {toString: () => { xs[1] = {toString: () => "new"}; xs.push(xs[0]); return "first"; }},
                {toString: () => "old"}
            ];
            console.log(xs.join("|") + " " + xs.length);
            """);
        Assert.Equal("first|new 3\n", output);
    }

    [Fact]
    public async Task JoinWritesEmptyTextWhenAConversionRemovesALaterIndex()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Label { toString: () => string; }
            const xs: Label[] = [
                {toString: () => { xs.pop(); return "first"; }},
                {toString: () => "second"}
            ];
            console.log(xs.join("|"));
            """);
        Assert.Equal((0, "first|\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task JoinDispatchesAtAUnionConstraint()
    {
        var output = await RunAsync("""
            interface Label { toString(): string; }
            class Mark { toString(): string { return "mark"; } }
            function show<T extends number | Label>(xs: T[]): string { return xs.join("|"); }
            console.log(show([123]) + " " + show([new Mark()]));
            """);
        Assert.Equal("123 mark\n", output);
    }

    // An absent element writes no text, whether join calls toString or writes primitives.
    [Fact]
    public async Task JoinWritesAbsentAndPresentUnionMembers()
    {
        var output = await RunAsync("""
            class Label { toString(): string { return "label"; } }
            const mixed: (Label | number | undefined)[] = [new Label(), undefined, -0];
            const flags: (boolean | undefined)[] = [false, undefined];
            const names: (string | null)[] = [null, "x", null];
            const none: undefined[] = [undefined, undefined];
            console.log(mixed.join(":") + " " + flags.join() + " " + names.join("-") + " " + none.join() + ` ${flags[1]}`);
            """);
        Assert.Equal("label::0 false, -x- , undefined\n", output);
    }

    [Theory]
    [InlineData("class P { private toString(): string { return 'p'; } } console.log(`${new P()}`);", "p")]
    [InlineData("class P { x = 1; } const p = new P(); console.log(String(p));", "[object Object]")]
    [InlineData("class N { toString(): string { return \"n\"; } } const n = new N(); console.log(\"a\" + n);", "an")]
    [InlineData("class N { private toString(): string { return 'n'; } } console.log([new N()].join());", "n")]
    [InlineData("function f<T>(x: T): string { return String(x); } console.log(f(7));", "7")]
    [InlineData("function f<T>(x: T): string { return `${x}`; } console.log(f(7));", "7")]
    [InlineData("function f(): void {} console.log(`${f()}`, String(f()), String.raw`${f()}`);", "undefined undefined undefined")]
    public async Task WhatHasText(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    [Theory]
    [InlineData("class P { toString(n: number | null): string { return 'p'; } } console.log(String(new P()));")]
    [InlineData("class N { toString(n: number | undefined): string { return 'n'; } } console.log([new N()].join());")]
    public async Task TextCannotSupplyARequiredArgument(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Equal("Converting a value whose toString requires an argument to text is not in Caldril at level 2. Call toString with its argument before converting or joining.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("class P { x = 1; } const p = new P(); console.log(`${p}`);")]
    [InlineData("interface I { x: number; } const i: I = { x: 1 }; console.log(`${i}`);")]
    [InlineData("class N { toString(): string { return \"n\"; } } class P { x = 1; } function f(u: N | P): string { return `${u}`; } console.log(f(new P()));")]
    [InlineData("const xs = [1, 2]; console.log(`${xs}`);")]
    [InlineData("const f = (x: number): number => x; console.log(`${f}`);")]
    [InlineData("function f(x: Function): string { return `${x}`; }")]
    [InlineData("function* g() { yield 1; } console.log(`${g()}`);")]
    [InlineData("class C {} console.log(`${C}`);")]
    public async Task ImplicitConversionRequiresAKnownTextMethod(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Equal("Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.", diagnostic.Message);
        Assert.StartsWith("`", source[diagnostic.Span.Start..diagnostic.Span.End]);
    }

    [Theory]
    [InlineData("function f(x: Function): string { return String(x); } console.log(f(() => 1).length > 0);", "true")]
    [InlineData("function f(x: Function): string { return String.raw`${x}`; } console.log(f(() => 1).length > 0);", "true")]
    [InlineData("function* g() { yield 1; } console.log(String(g()));", "[object Generator]")]
    [InlineData("function* g() { yield 1; } console.log(String.raw`${g()}`);", "[object Generator]")]
    public async Task ExplicitStringConversionProducesText(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    [Theory]
    [InlineData("class N { toString(): string { return \"n\"; } } const ns = [new N()]; ns.sort();", "Array.sort")]
    [InlineData("class C {} console.log(String(C));", "the text of a Function")]
    [InlineData("class C {} console.log(String.raw`${C}`);", "the text of a Function")]
    public async Task UnimplementedConversionsAreNamed(string source, string operation)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, diagnostic.Refusal);
        Assert.Contains($"cannot yet compile {operation}", diagnostic.Message);
    }
}
