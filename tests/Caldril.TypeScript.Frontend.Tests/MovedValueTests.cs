namespace Caldril.TypeScript.Frontend.Tests;

// A value that moves between types that store it differently stays the same value. The rows are the shapes that a
// generated sweep over kinds, destinations and routes found wrong.
public sealed class MovedValueTests
{
    // Each row compares inside a generic body, where T is the row's type: an equal pair, then an unequal one.
    // A union's scalars arrive in boxes, and two boxes of one value are equal.
    [Fact]
    public async Task EqualityInGenericCodeIsTheValuesOwn()
    {
        (string Type, string Left, string Equal, string Other)[] rows =
        [
            ("number", "1", "1", "2"), ("number | null", "1", "1", "null"), ("number | undefined", "0", "-0", "undefined"),
            ("number | string", "1", "1", "\"1\""), ("number | string", "\"a\"", "\"a\"", "\"b\""), ("boolean | null", "true", "true", "false"),
            ("bigint | undefined", "5n", "BigInt(\"5\")", "6n"), ("E | undefined", "E.B", "E.B", "E.A"), ("unknown", "1", "1", "true"),
            ("unknown", "null", "null", "undefined"), ("C | number", "c", "c", "new C()"), ("C | null", "c", "c", "null"),
        ];
        var checks = string.Join('\n', rows.Select((row, index) =>
            $"console.log({index}, all<{row.Type}>({row.Left}, {row.Equal}), all<{row.Type}>({row.Left}, {row.Other}));"));
        await PrintsAsync($$"""
            enum E { A, B }
            class C { }
            const c = new C();
            class Held<T> { constructor(private readonly value: T) { } is(other: T): boolean { return this.value === other; } }
            function chosen<T>(a: T, b: T): boolean { switch (a) { case b: return true; default: return false; } }
            function all<T>(a: T, b: T): string {
                return [a === b, !(a !== b), chosen(a, b), new Held(a).is(b), ((x: T) => x === b)(a)].map(x => x ? "=" : "!").join("");
            }
            {{checks}}
            function same<T>(a: T): boolean { return a === a; }
            console.log(same<number | null>(NaN), same(NaN), same<number | null>(null));
            """, string.Join('\n', rows.Select((_, index) => $"{index} ===== !!!!!")) + "\nfalse false true");
    }

    // A constant of type null or undefined is stored in every place that may hold one, in the place's own form.
    [Fact]
    public Task AnAbsentConstantIsStoredWhereAPlaceMayBeAbsent() => PrintsAsync("""
        class C { }
        const n: null = null, u: undefined = undefined;
        function f(): null { return null; }
        const a: (string | null)[] = [n, "x"];
        a.push(n); a.push(f()); a.unshift(n); a[2] = n;
        const b: (C | undefined)[] = [u];
        b.push(u); b.fill(u);
        const m = new Map<string | null, C | null | undefined>([[n, u]]);
        m.set(n, n); m.set("k", u);
        const s = new Set<string | null | undefined>([n]);
        s.add(n); s.add(u);
        function count(...xs: (string | null)[]): number { return xs.filter(x => x === null).length; }
        const d: Record<string, string | null> = { a: n };
        d["b"] = n;
        const g: (((x: number) => number) | null)[] = [n], o: ({ a: number } | null)[] = [n], l: (number[] | null)[] = [n];
        g.push(n); o.push(n); l.push(n);
        console.log(a.length, a.every(x => x === null), b.length, b[1] === undefined, m.get(null) === null, m.get("k") === undefined, m.size);
        const ns: null[] = [n, n];
        console.log(s.size, count(n, "a", n, ...a), count(...ns), d["b"] === null, g[1] === null, o[1] === null, l[1] === null);
        """, "5 true 2 true true true 2\n2 7 2 true true true true");

    // A function that returns only null stands where its result is held in the same form, and as an interface's method.
    [Fact]
    public Task AFunctionThatReturnsOnlyNullIsCalled() => PrintsAsync("""
        interface Finder { find(name: string): string | null; count(): number | null }
        class Never implements Finder { find(name: string): null { return null; } count(): null { return null; } }
        const f: Finder = new Never(), none = (): null => null, g: () => number | null = none, h: () => string | number | null = none, u: () => unknown = none;
        console.log(f.find("a"), f.count(), g() === null, h() === null, u() === null);
        """, "null null true true true");

    // `T & {}` is T without its absent values, whichever tests left it.
    [Fact]
    public Task ATypeParameterTestedAgainstBothAbsentValuesIsNonNullable() => PrintsAsync("""
        function either<T>(x: T): NonNullable<T> { if (x === null || x === undefined) throw new Error("absent"); return x; }
        function both<T>(x: T): NonNullable<T> { if (x !== undefined && x !== null) return x; throw new Error("absent"); }
        function held<T>(x: T): T & {} { if (x === null) throw new Error("null"); if (x === undefined) throw new Error("undefined"); const y: NonNullable<T> = x; return y; }
        console.log(either<number | null>(3) + 1, either("a"), both<string | undefined>("b"), held<boolean | null>(true));
        try { either(null); } catch (e) { console.log((e as Error).message); }
        """, "4 a b true\nabsent");

    // Array.isArray is false for a string, a number or a boolean, and what it guards then is never reached.
    [Fact]
    public Task AnArrayTestOfAPrimitiveIsFalse() => PrintsAsync("""
        enum E { A = "a" }
        const d: string | string[] = "x";
        console.log(Array.isArray(d) ? d.length : "text");
        function f(v: E | number | E[]): number { if (Array.isArray(v)) return v.length; if (Array.isArray(v)) { const w = v; return w.length; } return -1; }
        function g(v: boolean): number { if (Array.isArray(v)) { return v.length; } return 0; }
        console.log(f(E.A), f([E.A]), f(3), g(true));
        """, "text\n-1 1 -1 0");

    // A function held in a field or getter of another project's class is read and called, as in its own project.
    [Fact]
    public Task AFunctionInAnImportedFieldIsCalled() => PrintsAcrossAsync("""
        export class A {
            f = (x: number): number => x + 1;
            readonly g: (() => string) | undefined = () => "g";
            k?: () => number;
            static s = (x: number): number => x * 2;
            get h(): (x: string) => string { return x => x + "!"; }
            static get t(): () => string { return () => "t"; }
            o: (x: number, y?: number) => number = (x, y = 10) => x + y;
            r = (...xs: number[]): number => xs.length;
        }
        export class B { cb = (x: number): number => -x; }
        export class D extends B { }
        export class Box<T> { constructor(public cb: (x: T) => T) { } }
        """, """
        import { A, Box, D } from "Lib/lib.ts";
        const a = new A();
        console.log(a.f(1), new A().f(2), a.f?.(3), a.g?.(), a.k?.(), a.h("h"), A.s(4), A.t());
        console.log(a.o(1), a.o(1, 2), a.r(), a.r(1, 2), new D().cb(4));
        if (a.g) console.log(a.g());
        a.k = () => 3;
        console.log(a.k());
        console.log(new Box<number>(x => x + 1).cb(2), new Box<string | null>(x => x === null ? "none" : null).cb(null));
        """, "2 3 4 g undefined h! 8 t\n11 3 0 2 -4\ng\n3\n3 none");

    // An overloaded method's own signature holds each overload's arguments, functions among them.
    [Fact]
    public Task AFunctionReachesAnImportedOverload() => PrintsAcrossAsync("""
        export interface It { id: number; tag?: string }
        export class O {
            f(x: number[]): string; f(x: null, y: () => number): number;
            f(x: number[] | null, y?: () => number): string | number { return x === null ? y!() : "s" + x.length; }
            h(x: (n: number) => number): number; h(x: (n: number) => number, y: number): number;
            h(x: (n: number) => number, y = 2): number { return x(y); }
            on(k: "a", cb: (i: It) => void): string; on(k: "b", cb: (i: It) => void, more: number): string;
            on(k: "a" | "b", cb: (i: It) => void, more = 0): string { cb({ id: more }); return k; }
            m(cb: (i: It | null) => It): It; m(cb: ((i: It | null) => It) | null, n: number): It;
            m(cb: ((i: It | null) => It) | null, n = 1): It { return cb === null ? { id: n } : cb(null); }
        }
        """, """
        import { O } from "Lib/lib.ts";
        const o = new O();
        console.log(o.f([1, 2]), o.f(null, () => 5), o.h(x => x + 1), o.h(x => x + 1, 5));
        console.log(o.on("a", i => { console.log(i.id, i.tag); }), o.on("b", i => { console.log(i.id); }, 4));
        console.log(o.m(i => i ?? { id: 5 }).id, o.m(null, 6).id, o.m(i => ({ id: i === null ? 8 : 0 }), 6).id);
        """, "s2 5 3 6\n0 undefined\n4\na b\n5 6 8");

    // An instance of an imported class, or of one over an imported base, stands where its base does: under `as` and
    // as an override's result or parameter.
    [Fact]
    public Task AnImportedClassStandsWhereItsBaseDoes() => PrintsAcrossAsync("""
        export class B { b = 1; }
        export class C extends B { c = 2; }
        export abstract class F {
            abstract get(): B;
            opt(): B | null { return null; }
            take(x: C): string { return "F" + x.c; }
        }
        export function run(f: F): string { const o = f.opt(); return f.get().b + (o === null ? "none" : "b" + o.b) + f.take(new C()); }
        """, """
        import { B, C, F, run } from "Lib/lib.ts";
        class L extends B { l = 3; }
        class F1 extends F {
            override get(): C { return new C(); }
            override opt(): C { return new C(); }
            override take(x: B): string { return "1" + x.b; }
        }
        class F2 extends F { override get(): L { return new L(); } override opt(): L | null { return new L(); } }
        const fs: F[] = [new F1(), new F2()];
        for (const f of fs) console.log(run(f), f.get().b);
        const c = new C(), b = c as B, n: C | null = [c, null][0];
        console.log(b === c, (b as C).c, (new L() as B).b, (n as B | null) === c);
        """, "1b111 1\n1b1F2 1\ntrue 2 1 true");

    private const string ErrorLibrary = """
        export class NotFound extends Error { readonly kind = "nf"; code = 404; detail: string | number = "d"; hits?: number;
            get full(): string { return this.kind + ":" + this.message; }
            describe(prefix: string): string { return prefix + this.message; } log(): void { console.log("log nf"); } def(n = 1): number { return n; } }
        export class Box<T> { constructor(public val: T) {} get(): T { return this.val; } }
        """;

    // a member each class of a union declares, on a union of a library's class, another library's
    // and this program's. Their slots differ, so each is read by its own class.
    [Theory]
    [InlineData("console.log(e.message, e.code, e.kind, e.detail, e.hits ?? \"-\", e.full, `${e.name}`);", "nm 404 nf d - nf:nm Error\ntm 2 two 7 5 tm! Error\nlm 3 local true 0 <lm> Error")]
    [InlineData("const { message, code: c, hits = 9, full } = e; console.log(message, c, hits, full);", "nm 404 9 nf:nm\ntm 2 5 tm!\nlm 3 0 <lm>")]
    [InlineData("const f = ({ message, kind }: U): string => message + kind; console.log(f(e));", "nmnf\ntmtwo\nlmlocal")]
    [InlineData("let message = \"\", code = 0; ({ message, code } = e); console.log(message, code);", "nm 404\ntm 2\nlm 3")]
    [InlineData("let n = 0; const next = (): U => { n++; return e; }; console.log(next().describe(`${n}`), n); e.log();", "1nm 1\nlog nf\n1tm 1\nlog two\n1lm 1\nlog local")]
    [InlineData("const f = e.describe; const { describe } = e; const detached = (fn: (s: string) => string): boolean => { try { fn(\"p\"); return false; } catch (err) { return err instanceof TypeError; } }; console.log(detached(f), detached(describe));", "true true\ntrue true\ntrue true")]
    [InlineData("switch (e.kind) { case \"nf\": console.log(\"a\", e.code); break; case \"two\": console.log(\"b\", e.full); break; default: console.log(\"c\", e.message); }", "a 404\nb tm!\nc lm")]
    [InlineData("if (e instanceof NotFound) console.log(e.full); else console.log(e.kind, e.message);", "nf:nm\ntwo tm\nlocal lm")]
    [InlineData("try { throw e; } catch (x) { if (x instanceof NotFound || x instanceof Two || x instanceof Local) { const { code } = x; console.log(x.message, code, x.describe(\"p\")); } }", "nm 404 pnm\ntm 2 ptm\nlm 3 plm")]
    [InlineData("const g = <E extends U>(x: E): string => x.message + x.describe(\"-\"); console.log(g(e), [e].map(({ code }) => code)[0]);", "nm-nm 404\ntm-tm 2\nlm-lm 3")]
    public async Task AUnionOfClassesOfSeveralProjectsReadsEachByItsOwnLayout(string use, string expected)
    {
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", ErrorLibrary));
        var second = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Two", [], ("two.ts", """
            export class Two extends RangeError { pad = "p"; hits?: number = 5; detail: string | number = 7; code = 2; readonly kind = "two";
                log(): void { console.log("log two"); } describe(prefix: string): string { return prefix + this.message; } get full(): string { return this.message + "!"; }
                constructor(message: string) { super(message); this.name = "Error"; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [first, second], [("app.ts", $$"""
            import { NotFound } from "Lib/lib.ts";
            import { Two } from "Two/two.ts";
            class Local extends Error { full = "<lm>"; readonly kind = "local"; hits?: number = 0; code = 3; detail = true;
                describe(prefix: string): string { return prefix + this.message; } log(): void { console.log("log local"); } }
            type U = NotFound | Two | Local;
            const show = (e: U): void => { {{use}} };
            show(new NotFound("nm")); show(new Two("tm")); show(new Local("lm"));
            """)]);
        Assert.Equal(expected + "\n", run.StandardOutput + run.StandardError);
    }

    // The library's class first, though the local one derives from it; a generic class at two instantiations; and a filter
    // that proves one member of a union of two classes of one library.
    [Fact]
    public Task AUnionWithAnImportedClassReadsSubclassesInstantiationsAndFilteredElements() => PrintsAcrossAsync(ErrorLibrary + """
        export class Denied extends TypeError { readonly kind = "de"; code = 403; }
        """, """
        import { NotFound, Denied, Box } from "Lib/lib.ts";
        class Lost extends NotFound { override code = 5; override describe(p: string): string { return p + "lost"; } }
        class Own { val = true; }
        const sub = (e: NotFound | Lost): string => e.code + e.describe("/");
        const val = (b: Box<number> | Box<string> | Own): string => { const { val } = b; return `${val}${b.val}`; };
        const xs: (NotFound | Denied)[] = [new NotFound("a"), new Denied("b")];
        console.log(sub(new NotFound("n")), sub(new Lost("l")), val(new Box(1)), val(new Box("s")), val(new Own()), xs.filter(e => e.kind === "de")[0].code);
        """, "404/n 5/lost 11 ss truetrue 403");

    // The library's interface with several signatures is one function in both projects, and a method read from a union of
    // the library's class and this program's is the one that the object has.
    [Fact]
    public Task FunctionsWithSeveralSignaturesAndMethodsOfUnionsCrossProjects() => PrintsAcrossAsync("""
        export interface P { a: number; }
        export interface Read { (n: number): P; (n: number, s: string): string; }
        export const use = (f: Read): string => `${f(1).a + 1} ${f(2, "l")}`;
        export function make(k: number): Read {
            function read(n: number): P; function read(n: number, s: string): string;
            function read(n: number, s?: string): P | string { return s === undefined ? { a: n * k } : s + n * k; }
            return read;
        }
        export class Far { def(n = 1): number { return n; } give(): P { return { a: 6 }; } }
        """, """
        import { use, make, Far, type P, type Read } from "Lib/lib.ts";
        class Near { def(...n: number[]): string { return "n" + n.length; } give(): string { return "near"; } }
        function own(n: number): P; function own(n: number, s: string): string;
        function own(n: number, s?: string): P | string { return s === undefined ? { a: -n } : `${s}-${n}`; }
        const f: Read = make(10); console.log(use(f), use(own), f(3).a + 1, f(4, "a"));
        const show = (e: Far | Near): string => { const d = e.def; const g = e.give; const r = g(); return `${d()} ${typeof r === "string" ? r : r.a + 1}`; };
        console.log(show(new Far()), show(new Near()));
        """, "11 l20 0 l-2 31 a40\n1 7 n0 near");

    // Each class of the union stores the member at its own type, whose form another class's type does not share.
    [Theory]
    [InlineData("number", "1", "string", "\"s\"", "2,2,2 s,s,s")]
    [InlineData("boolean", "true", "number", "4", "true,true,true 5,5,5")]
    [InlineData("number", "1", "number | undefined", "undefined", "2,2,2 -,-,-")]
    [InlineData("number | undefined", "3", "number", "4", "4,4,4 5,5,5")]
    [InlineData("string | number", "7", "boolean", "false", "8,8,8 false,false,false")]
    public Task AUnionReadsAMemberAtTheTypeEachClassStores(string imported, string first, string local, string second, string expected) => PrintsAcrossAsync(
        $"export class A {{ x: {imported} = {first}; get g(): {imported} {{ return this.x; }} m(): {imported} {{ return this.x; }} }}", $$"""
        import { A } from "Lib/lib.ts";
        class B { x: {{local}} = {{second}}; get g(): {{local}} { return this.x; } m(): {{local}} { return this.x; } }
        const text = (v: string | number | boolean | undefined): string => typeof v === "number" ? `${v + 1}` : v === undefined ? "-" : `${v}`;
        const show = (v: A | B): string => { const { x } = v; return [text(x), text(v.g), text(v.m())].join(); };
        console.log(show(new A()), show(new B()));
        """, expected);

    // A class that declares its base's field again has no slot of its own for it in its module's contract: the slot is the base's,
    // of its own library, of another one, or the runtime error's. Each was refused as an altered module, or an internal error.
    [Theory]
    [InlineData("Base", "override code = 22; override readonly kind = \"two\"; override name = \"Two\";", "")]
    [InlineData("Base", "override readonly kind = \"two\"; override name = \"Two\"; constructor(m: string, override code = 22) { super(m); }", "")]
    [InlineData("Middle", "override code = 22; override readonly kind = \"two\"; override name = \"Two\";", "export class Middle extends Base { override code = 7; }\n")]
    public async Task AFieldALibraryClassRedeclaresIsItsBasesSlot(string parent, string members, string between)
    {
        const string root = "export class Base extends Error { code = 1; readonly kind: string = \"base\"; tag = \"t\"; bump(): number { return ++this.code; } }\n";
        const string use = "Two(\"m\"), base: Base = two;\nclass Three extends Two { override code = 33; }\nconst { code, kind, name } = two;\n" +
            "console.log(two.code, code, kind, name, two.message, two.tag, base.code, two.bump(), two.code, new Three(\"x\").code);\ntwo.code = 5; console.log(base.code);";
        const string expected = "22 22 two Two m t 22 23 23 33\n5\n";
        var derived = $"{between}export class Two extends {parent} {{ {members} }}";
        var one = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", root + derived));
        var together = await TypeScriptProjects.RunAsync(TestLevel.Level3, [one], [("app.ts", "import { Two, type Base } from \"Lib/lib.ts\";\nconst two = new " + use)]);
        Assert.Equal(expected, together.StandardOutput + together.StandardError);
        var first = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Root", [], ("root.ts", root));
        var second = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [first], ("lib.ts", "import { Base } from \"Root/root.ts\";\n" + derived));
        var apart = await TypeScriptProjects.RunAsync(TestLevel.Level3, [first, second], [("app.ts", "import { Two } from \"Lib/lib.ts\";\nimport type { Base } from \"Root/root.ts\";\nconst two = new " + use)]);
        Assert.Equal(expected, apart.StandardOutput + apart.StandardError);
    }

    // A member of an instantiation of a library's generic class, taken by a pattern.
    [Fact]
    public Task APatternOverAnImportedGenericClassReadsItsMembersAtItsArguments() =>
        PrintsAcrossAsync(ErrorLibrary, "import { Box } from \"Lib/lib.ts\";\nconst { val } = new Box(4); let text = \"\"; ({ val: text } = new Box(\"s\")); console.log(val + 1, text);", "5 s");

    // A class below a library's generic class has that class's members at the arguments the classes between
    // pass it, whatever their form: `Row<V>` holds a `Map<string, V>[]`.
    [Theory]
    [InlineData("Num", "new Num()", "s.val + 1, s.count, s.get() + 1, s.find(0) === undefined, s.g + 1, s.pair().v + 1", "10 1 10 true 10 10")]
    [InlineData("Num", "new Num()", "s.map(x => \"m\" + x), s.put(4, { n: 3 }), s.val, (s.val = 6), s.get(), ++s.count, (s.g = 8), s.val", "m9 3 4 6 6 2 8 8")]
    [InlineData("Num, Box", "new Num()", "(({ val, count }: Num) => val + count)(s), ((b: Box<number>) => b.find(1))(s), s instanceof Box", "10 5 true")]
    [InlineData("Num, type Item", "new Num()", "((u: Num | Item) => \"val\" in u ? u.val : u.id)(s), ((u: Num | Item) => u instanceof Num ? u.get() : 0)(s)", "9 9")]
    [InlineData("Num", "new Num()", "((t: Num | undefined) => t?.val)(s), ((t: Num | undefined) => t?.pair().k)(s), (<X extends Num>(x: X) => x.val)(s)", "9 k 9")]
    [InlineData("Row", "new Row<number>(new Map([[\"a\", 1]]))", "s.val.length, s.val[0].get(\"a\"), s.find(1)?.length, s.pair().v.length, s.get()[0].size", "1 1 1 1 1")]
    public Task AMemberInheritedFromAnImportedGenericClassIsUsedAtItsArguments(string imports, string made, string shown, string expected) => PrintsAcrossAsync("""
        export interface Opt { n: number }
        export class Item { constructor(public id: number) {} }
        export class Box<T> {
            count = 1; m: T | undefined;
            constructor(public val: T) { this.m = val; }
            get(): T { return this.val; }
            find(k: number): T | undefined { return k > 0 ? this.m : undefined; }
            put(x: T, o: Opt): number { this.val = x; return o.n; }
            map<U>(f: (x: T) => U): U { return f(this.val); }
            get g(): T { return this.val; }
            set g(x: T) { this.val = x; }
            pair(): { v: T; k: string } { return { v: this.val, k: "k" }; }
        }
        export class Num extends Box<number> { override val = 9; constructor() { super(5); } }
        class Rows<U> extends Box<U[]> {}
        export class Row<V> extends Rows<Map<string, V>> { constructor(m: Map<string, V>) { super([m]); } }
        """, $"import {{ {imports} }} from \"Lib/lib.ts\";\nconst s = {made};\nconsole.log({shown});", expected);

    // A generic base's member that mixes T with another type is held as the library
    // laid it out for every T, and has its declared type at the subclass's arguments.
    [Theory]
    [InlineData("class S extends Base<string> { size(): number { return this.value?.length ?? -1; } }\nconst s = new S(\"abc\"); console.log(s.size(), s.value); s.value = undefined; console.log(s.size(), s.find(1));", "3 abc\n-1 undefined")]
    [InlineData("class S extends Base<number> { override value: number | undefined = 7; }\nconst s = new S(1), b: Base<number> = s; console.log(s.value, b.find(1)); b.value = 2; console.log((s.value ?? 0) + 1);", "7 7\n3")]
    [InlineData("class S extends Base<string> { override find(k: number): string | undefined { return k > 5 ? \"big\" : super.find(k); } }\nconst b: Base<string> = new S(\"x\"); console.log(b.find(9), b.find(1), b.find(0));", "big x undefined")]
    [InlineData("class S extends Base<number> { override emit(x: number, o: Opt): string { return \"S\" + super.emit(x + 1, o); } }\nconst s = new S(1); console.log(s.emit(1, { n: 4 }), s.value, s.on((x, o) => x + o.n), s.fn(2, { n: 5 }));", "Se4 2 10 f5")]
    [InlineData("class S extends Base<string> { constructor(readonly z: number, v?: string) { super(v); this.fn = (x, o) => x + o.n; } }\nconst s = new S(1); console.log(s.value, s.fn(\"q\", { n: 6 }), s.z);", "undefined q6 1")]
    [InlineData("class S<U> extends Base<U> { override pair(): { v: U | undefined; k: string } { return { v: super.pair().v, k: \"S\" }; } }\nconst s = new S<string>(\"p\"), b: Base<string> = s; console.log(s.pair().v, b.pair().k, b.pair().v?.length);", "p S 1")]
    [InlineData("class M extends Base<string> {}\nclass S extends M { override value: string | undefined = \"d\"; }\nconst s = new S(\"x\"); const { value, item } = s; console.log(value, item?.v, ((t: S | undefined) => t?.item?.v)(s));", "d x x")]
    [InlineData("interface W { value: string | undefined; find(k: number): string | undefined }\nclass S extends Base<string> {}\nconst w: W = new S(\"w\"); w.value = \"y\"; console.log(w.find(1), w.value);", "y y")]
    public async Task AnImportedGenericBasesMembersMixItsParameterWithOtherTypes(string source, string expected)
    {
        const string library = """
            export interface Opt { n: number }
            export class Base<T> {
                value: T | undefined;
                fn: (x: T, o: Opt) => string;
                item: { v: T | undefined } | undefined;
                private hidden: T | undefined;
                constructor(v: T | undefined) { this.value = v; this.hidden = v; this.fn = (x, o) => "f" + o.n; this.item = { v }; }
                find(k: number): T | undefined { return k > 0 ? this.value : undefined; }
                emit(x: T, o: Opt): string { this.value = x; return "e" + o.n; }
                on(f: (x: T, o: Opt) => number): number { return this.value === undefined ? 0 : f(this.value, { n: 8 }); }
                pair(): { v: T | undefined; k: string } { return { v: this.value, k: "k" }; }
            }
            """;
        await PrintsAcrossAsync(library, $"import {{ Base{(source.Contains("Opt", StringComparison.Ordinal) ? ", type Opt" : "")} }} from \"Lib/lib.ts\";\n" + source, expected);
        // The same program with the class in it.
        await PrintsAsync(library.Replace("export ", "", StringComparison.Ordinal) + "\n" + source, expected);
    }

    // The base and override share a slot. A store through the base is visible to both.
    [Theory]
    [InlineData("class S extends Base<string> { override value: string = \"a\"; }")]
    [InlineData("class M extends Base<string> {}\nclass S extends M { override value: string = \"a\"; }")]
    public async Task AnOverrideFieldSharesItsGenericBasesSlot(string source)
    {
        const string declared = "export class Base<T> { value: T | undefined; }";
        var program = source + "\nconst s = new S(); const base: Base<string> = s; console.log(base.value); base.value = 'b'; console.log(s.value);";
        await PrintsAcrossAsync(declared, "import { Base } from 'Lib/lib.ts';\n" + program, "a\nb");
        await PrintsAsync(declared["export ".Length..] + "\n" + program, "a\nb");
    }

    // two classes with nothing in common but the runtime's error, or no base at all, or one of them a
    // library's: a function held in a field or getter is read by its class and called, a generic method runs its class's code, and a
    // field is written where its class keeps it.
    [Theory]
    [InlineData("console.log(v.fn(3), v.getter(2)); v.log(\"q\"); console.log(v.maybe?.(1) ?? \"none\");", "a3 2\na q\n2\nb3 4\nb q\nnone", true)]
    [InlineData("const w: U | undefined = v; console.log(w?.fn(2)); [v].forEach(x => x.log(\"r\"));", "a2\na r\nb2\nb r", true)]
    [InlineData("console.log(v.same(4), v.same(\"s\"), v.same<string | number>(5), v.code); const g = <T,>(x: T): T => v.same(x); console.log(g(true));", "4 s 5 4\ntrue\n4 s 5 5\ntrue", false)]
    [InlineData("v.each([1, 2], x => { console.log(x + 1); }); const [p, q] = v.pair(1, \"z\"); console.log(p, q);", "2\n3\n1 z\n2\n3\n1 z", false)]
    [InlineData("v.code = 9; console.log(v.code); v.detail = 5; console.log(v.detail); v.detail = \"w\"; console.log(v.detail);", "9\n5\nw\n9\n5\nw", true)]
    [InlineData("v.hits = 4; console.log(v.hits); v.hits = undefined; console.log(v.hits === undefined); v.fn = n => `new${n}`; console.log(v.fn(2));", "4\ntrue\nnew2\n4\ntrue\nnew2", true)]
    [InlineData("let n = 0; const at = (): U => { n = n * 10 + 1; return v; }, value = (): number => { n = n * 10 + 2; return 7; }; at().code = value(); const r = (v.code = v.code + 1); console.log(n, r, v.code);", "12 8 8\n12 8 8", true)]
    public async Task AUnionOfUnrelatedClassesCallsItsFunctionsAndWritesItsFields(string use, string expected, bool imported)
    {
        static string Class(string name, string parent, string mark, int code, string pad, string maybe, bool generic) =>
            $$"""class {{name}}{{parent}} { {{pad}} code = {{code}}; detail: string | number = "d"; hits?: number; fn: (n: number) => string = n => `{{mark}}${n}`; log: (s: string) => void = s => { console.log("{{mark}}", s); }; maybe?: (n: number) => number = {{maybe}}; get getter(): (n: number) => number { return n => n * this.code; } """ +
            (generic ? "same<T>(x: T): T { this.code++; return x; } each<T>(xs: T[], f: (x: T) => void): void { for (const x of xs) f(x); } pair<A, B>(a: A, b: B): [A, B] { return [a, b]; } }" : "}");
        foreach (var (first, second) in new[] { (" extends Error", " extends RangeError"), ("", ""), ("", " extends TypeError") })
            foreach (var library in imported ? new[] { false, true } : [false])
            {
                var a = Class("A", first, "a", 1, "", "n => n + 1", !imported);
                await PrintsAcrossAsync(library ? "export " + a : "export class N {}", (library ? "import { A } from \"Lib/lib.ts\";" : a) + "\n" +
                    Class("B", second, "b", 2, "pad = \"p\"; more = 1;", "undefined", !imported) + "\ntype U = A | B;\nfunction use(v: U): void { " + use + " }\nuse(new A()); use(new B());", expected);
            }
    }

    [Fact]
    public async Task UnrelatedClassesCanShareAGenericMethodSignature()
    {
        var run = await Toolchain.RunLevel4Async("""
            class G<T> { constructor(public t: T) {} two<U>(u: U): [T, U] { return [this.t, u]; } }
            class A extends G<string> {}
            class B { b = 1; two<U>(u: U): [number, U] { return [1, u]; } }
            function t(v: A | B): void { console.log(v.two(true).join()); }
            t(new A("a")); t(new B());
            """);
        Assert.Equal((0, "a,true\n1,true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("w.n = 5;")]
    [InlineData("const v: W | L = Math.random() > 2 ? new L() : w; v.n = 5;")]
    public Task ADeclaredWritableOverrideUpdatesTheBaseSlot(string use) =>
        PrintsAcrossAsync("export class R { readonly n: number = 1; }\nexport class W extends R { override n = 2; }",
            "import { W, R } from 'Lib/lib.ts';\nclass L { l = 1; n = 1; }\nconst w = new W(); const r: R = w;\n" + use +
            "\nconsole.log(w.n, r.n);", "5 5");

    [Fact]
    public async Task TheBaseViewOfAnOverrideRemainsReadonly()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts",
            "export class R { readonly n: number = 1; } export class W extends R { override n = 2; }"));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [library.Module],
            ("app.ts", "import { W, R } from 'Lib/lib.ts'; const r: R = new W(); r.n = 5;"));
        Assert.Equal("TS2540", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Theory]
    [InlineData("[e.code] = [1]; console.log(e.code);", "1\n1")]
    [InlineData("console.log(e.def());", "1\n0")]
    public Task AUnionWithAnImportedClassUsesTheSelectedMember(string use, string expected) =>
        PrintsAcrossAsync(ErrorLibrary, $$"""
            import { NotFound } from "Lib/lib.ts";
            class Local extends Error { code = 3; describe(prefix: string): string { return prefix; } log(): void {} def(...n: number[]): number { return n.length; } }
            const show = (e: NotFound | Local): void => { {{use}} };
            show(new NotFound("n")); show(new Local("l"));
            """, expected);

    // NonNullable<T> is held as T is, so an imported function's or method's value is converted at the call. Each was a wrong number.
    [Fact]
    public Task AnImportedNonNullableIsTheValue() => PrintsAcrossAsync("""
        export function present<T>(x: T): NonNullable<T> { if (x === null || x === undefined) throw new Error("absent"); return x; }
        export function widen<T>(x: NonNullable<T>): T { return x; }
        export class Box<T> { constructor(private v: T) { } get(): NonNullable<T> { return this.v!; } as<U>(u: U): NonNullable<U> { return u!; } }
        export class Full<T> { #v: T; constructor(v: NonNullable<T>) { this.#v = v; } get(): T { return this.#v; } }
        """, """
        import { present, widen, Box, Full } from "Lib/lib.ts";
        enum E { A, B }
        console.log(present<number | null>(3) + 1, present<boolean | undefined>(true), present<string | null>("s"), present<E | null>(E.B), present<number | string | null>(4), present(5));
        console.log(widen<number | null>(3), new Box<number | null>(6).get() + 1, new Box(1).as<number | undefined>(7) + 1, new Full<number | null>(8).get());
        """, "4 true s 1 4 5\n3 7 8 8");

    // A library gets the caller's representation of NonNullable<T> inside another type (PresentElementTests).
    [Theory]
    [InlineData("function f<T>(x: T): Map<string, NonNullable<T>> { return new Map([[\"a\", x!]]); }", "f<number | null>(3).get(\"a\")", "3")]
    [InlineData("async function f<T>(x: T): Promise<NonNullable<T>> { return x!; }", "await f<number | null>(3)", "3")]
    [InlineData("function f<T, R>(x: T, g: (x: NonNullable<T>) => R): R { return g(x!); }", "f<number | null, number>(3, x => x + 1)", "4")]
    [InlineData("function f<T>(xs: NonNullable<T>[]): number { return xs.length; }", "f<number | null>([3])", "1")]
    [InlineData("class f<T> { constructor(public v: NonNullable<T>) { } }", "new f<number | null>(3).v", "3")]
    public async Task AnImportedNonNullableInsideAnotherTypeMatchesTheLocalCall(string declaration, string use, string expected)
    {
        Assert.Equal(expected + "\n", (await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"{declaration} console.log({use});")).StandardOutput.ReplaceLineEndings("\n"));
        await PrintsAcrossAsync("export " + declaration, $"import {{ f }} from \"Lib/lib.ts\"; console.log({use});", expected);
    }

    // A class extends another project's whose fields, constructor and methods hold functions.
    [Fact]
    public Task AnImportedClassWithFunctionsInItsFieldsIsExtended() => PrintsAcrossAsync("""
        export interface Item { i: number }
        export type Ev = { k: "a"; n: number } | { k: "b"; s: string };
        export class Source {
            onItem: ((x: Item) => Item | null) | null = null;
            write: (line: string) => void = line => console.log(line);
            #secret: (e: Ev) => string;
            constructor(secret: (e: Ev) => string, protected readonly twice: (n: number) => () => number) { this.#secret = secret; }
            pick(f: (e: Ev) => string): (e: Ev) => string { return f; }
            send(e: Ev): string { return this.pick(this.#secret)(e); }
        }
        export class Emitter<T> {
            handlers: ((x: T) => void)[] = [];
            log: ((e: Ev) => string) | undefined;
            on(h: (x: T) => void): () => void { this.handlers.push(h); return () => { this.handlers = []; }; }
            emit(x: T): void { for (const h of this.handlers) h(x); }
        }
        """, """
        import { Source, Emitter } from "Lib/lib.ts";
        class S extends Source {
            count = 0;
            override pick(f: Parameters<Source["pick"]>[0]) { this.count++; return super.pick(f); }
            four(): number { return this.twice(2)(); }
        }
        const s = new S(e => e.k === "a" ? "n" + e.n : e.s, n => () => n * 2);
        s.onItem = x => x.i > 0 ? x : null;
        s.write("w" + s.onItem({ i: 3 })?.i + (s.onItem({ i: 0 }) === null));
        console.log(s.send({ k: "a", n: 1 }), s.send({ k: "b", s: "z" }), s.count, s.four());
        class E extends Emitter<number | null> { sent = 0; override emit(x: number | null): void { this.sent++; super.emit(x); } }
        const e = new E(), off = e.on(x => console.log("got", x));
        e.log = v => v.k; e.emit(5); e.emit(null); off(); e.emit(6);
        console.log(e.sent, e.log({ k: "a", n: 1 }));
        """, "w3true\nn1 z 2 4\ngot 5\ngot null\n3 a");

    // A generic class's member that names no type parameter is held alike at every argument.
    [Fact]
    public Task AnImportedGenericBaseKeepsItsClosedMembers() => PrintsAcrossAsync("""
        export interface Options { name: string; done?: (r: Options) => void }
        export class Base<T> {
            state: number | string = "new";
            constructor(public options: Options, private first: T, private note: ((e: string | number) => void) | null = null) { }
            describe(o: Options): Options | undefined { return o.name === "" ? undefined : o; }
            go(): T { this.note?.(this.state); this.options.done?.(this.options); return this.first; }
        }
        """, """
        import { Base, type Options } from "Lib/lib.ts";
        class D extends Base<number | null> { extra = 5; override describe(o: Options) { return super.describe({ name: o.name + "!" }); } }
        const d = new D({ name: "o", done: r => console.log("done", r.name) }, 3, e => console.log("note", e));
        console.log(d.go(), d.extra, d.options.name, d.describe({ name: "q" })?.name);
        d.state = 4;
        console.log(d.go(), new D({ name: "" }, null).go());
        """, "note new\ndone o\n3 5 o q!\nnote 4\ndone o\n3 null");

    [Theory]
    [InlineData("function f(x: Map<string, number> | string[]): number { return Array.isArray(x) ? 1 : 2; } console.log(f([]));", "1")]
    [InlineData("type U = string | Set<number> | null; class A { v: U = null; } console.log(new A().v === null);", "true")]
    [InlineData("interface I { v: Map<string, number> | string; } const i: I = { v: \"1\" }; console.log(i.v === \"1\");", "true")]
    [InlineData("class B<V> { constructor(public v: V) { } } const c = new B(3); const b: B<number | null> = c; console.log(b.v);", "3")]
    public async Task AUnionOrReadOnlyUseCanKeepTheOriginalValue(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const v: number = null!; console.log(v);", "The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.")]
    [InlineData("class Q { n: number = undefined!; } console.log(new Q().n);", "The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.")]
    [InlineData("class Q { static n: number = null!; } console.log(Q.n);", "The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.")]
    public async Task ARefusalNamesTheRepair(string source, string repair)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Contains(repair, Assert.Single(result.Diagnostics.Items, static d => d.IsError).Message, StringComparison.Ordinal);
    }

    // The forms those messages name.
    [Fact]
    public Task TheNamedRepairsRun() => PrintsAsync("""
        type U = { kind: "a"; value: Map<string, number> } | { kind: "b"; value: string[] };
        function f(x: U): number { return x.kind === "a" ? x.value.size : x.value.length; }
        class B<K, V> { constructor(public k: K, public v: V) { } }
        class Q { n!: number; }
        const b: B<number, number | null> = new B<number, number | null>(3, null), q = new Q();
        let v: number;
        v = 2; q.n = 5;
        console.log(f({ kind: "a", value: new Map([["x", 1]]) }), f({ kind: "b", value: [] }), b.v, q.n, v);
        """, "1 0 null 5 2");

    // A union of one library's error classes is held as the runtime error class they share, which declares these fields.
    [Fact]
    public Task AUnionOfImportedErrorsReadsTheFieldsOfError() => PrintsAcrossAsync("""
        export class Missing extends Error { code = 1; }
        export class Denied extends RangeError { code = 2; constructor() { super("denied"); } }
        """, """
        import { Missing, Denied } from "Lib/lib.ts";
        const show = (e: Missing | Denied): string => e.name + " " + e.message;
        const either = (e: Missing | TypeError | null): string => e?.message ?? "none";
        console.log(show(new Missing("m")), show(new Denied()), either(new TypeError("t")), either(new Missing("n")), either(null));
        """, "Error m RangeError denied t n none");

    // An overloaded method's argument and result whose type the module's contract states only in part.
    [Fact]
    public Task AnImportedOverloadTakesArraysTuplesAndFunctions() => PrintsAcrossAsync("""
        export interface I { i: number }
        export class H {
            a(x: (number | null)[]): (number | null)[]; a(x: (number | null)[], n: number): (number | null)[];
            a(x: (number | null)[], n = 0): (number | null)[] { x.push(n); return x; }
            t(x: [number, string]): string; t(x: [number, string], y: [number, string]): string;
            t(x: [number, string], y?: [number, string]): string { return x[1] + x[0] + (y === undefined ? "-" : y[1] + y[0]); }
            f(x: (x: I) => I | null): (x: I) => I | null; f(x: (x: I) => I | null, n: number): (x: I) => I | null;
            f(x: (x: I) => I | null, n = 0): (x: I) => I | null { return n > 0 ? x : () => null; }
        }
        """, """
        import { H } from "Lib/lib.ts";
        const h = new H(), xs: (number | null)[] = [1, null];
        console.log(h.a(xs, 4) === xs, h.a(xs).length, xs[1], xs[2]);
        console.log(h.t([1, "a"]), h.t([1, "a"], [2, "b"]));
        console.log(h.f(x => x, 1)({ i: 6 })?.i, h.f(x => x)({ i: 6 }) === null);
        """, "true 4 null 4\na1- a1b2\n6 true");

    // A program's class over a library's class that itself extends an instantiation. Fields, methods, accessors and constructor
    // are those of the instantiation, and an override in the program answers a call made by the library.
    [Fact]
    public Task AClassExtendsALibrarysClassOverAnInstantiation() => PrintsAcrossAsync("""
        export class Box<T> {
            protected held: T[] = [];
            constructor(public v: T) {}
            get last(): T { return this.held.length > 0 ? this.held[this.held.length - 1]! : this.v; }
            put(x: T): number { this.held.push(x); return this.held.length; }
            show(): string { return "box " + this.text(this.v); }
            text(x: T): string { return typeof x; }
        }
        export class Pair<K extends string, V> extends Box<Map<K, V>> { constructor(k: K, v: V) { super(new Map<K, V>([[k, v]])); } }
        export class Sub extends Box<number> { constructor() { super(5); } override text(x: number): string { return "n" + x; } }
        export class Names extends Pair<string, number> { count(): number { return this.v.size; } }
        export const showBox = (b: Box<number>): string => b.show();
        """, """
        import { Sub, Names, type Box, showBox } from "Lib/lib.ts";
        class Mine extends Sub { extra = 1; override text(x: number): string { return super.text(x) + "!"; } both(): number { return this.v + this.extra + this.held.length; } }
        class More extends Mine { override put(x: number): number { return super.put(x + 1) * 10; } }
        class Ages extends Names { constructor() { super("a", 3); } age(): number | undefined { return this.v.get("a"); } }
        const m = new More(), b: Box<number> = m, a = new Ages();
        console.log(b.put(7), m.last, m.both(), m.show(), showBox(m), b instanceof Sub);
        console.log(a.age(), a.count(), a.put(new Map([["b", 1]])), a.last.has("b"));
        """, "10 8 7 box n5! box n5! true\n3 1 1 true");

    // The same through a second library, each layer adding type arguments of its own.
    [Fact]
    public async Task AClassExtendsInstantiationsAcrossThreeProjects()
    {
        var one = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "One", [], ("one.ts", """
            export class Root<T> { items: T[] = []; add(x: T): this { this.items.push(x); this.added(x); return this; } added(x: T): void { } first(): T | undefined { return this.items[0]; } }
            export class Lists<U> extends Root<U[]> { flat(): U[] { const all: U[] = []; for (const x of this.items) all.push(...x); return all; } }
            """));
        var two = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Two", [one], ("two.ts", """
            import { Lists } from "One/one.ts";
            export class Numbers extends Lists<number> { sum(): number { let n = 0; for (const x of this.flat()) n += x; return n; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [one, two], [("app.ts", """
            import { Numbers } from "Two/two.ts";
            class Logged extends Numbers { log = ""; override added(x: number[]): void { this.log += x.length + ";"; } }
            const l = new Logged().add([1, 2]).add([3]);
            console.log(l.sum(), l.log, l.first()!.length, l.flat().length);
            """)]);
        Assert.Equal("6 2;1; 2 3\n", run.StandardOutput + run.StandardError);
    }

    // A method read as a value from a closed class over a generic one, and a call through two such closed classes.
    [Fact]
    public Task AnInheritedMethodOfAnInstantiationIsAValue() => PrintsAsync("""
        class Base<T> { constructor(public v: T) {} emit(x: T): string { return typeof x + " " + typeof this.v; } last(): T { return this.v; } }
        class S extends Base<string> { override emit(x: string): string { return "S " + super.emit(x); } }
        class R extends S { }
        const s = new S("a"), r = new R("b");
        const g = (x: string) => s.emit(x), h = () => r.last(), { emit } = r;
        try { emit("y"); } catch (e) { console.log(e instanceof TypeError); }
        const run = (f: (x: string) => string): string => f("q");
        console.log(g("x"), h(), r.emit("y"), run(g), r.last(), r.emit("z"));
        """, "true\nS string string b S string string S string string b S string string");

    // An exported class's code alone names a private member, so its storage is decided at the definition.
    [Theory]
    [InlineData("(T | undefined)[]", "[v, undefined]", "x.length", "2")]
    [InlineData("Map<string, T | undefined>", "new Map<string, T | undefined>([[\"a\", v]])", "x.size", "1")]
    [InlineData("Set<string | T>", "new Set<string | T>([\"a\", v])", "x.size", "2")]
    [InlineData("[string, T][]", "[[\"k\", v]]", "x[0]![0]", "k")]
    [InlineData("(x: T | undefined) => T | undefined", "(x: T | undefined): T | undefined => x ?? v", "x(undefined) === this.first", "true")]
    [InlineData("Promise<T | undefined>", "Promise.resolve<T | undefined>(v)", "typeof x", "object")]
    [InlineData("Box<T | undefined>", "new Box<T | undefined>(v)", "x.b === this.first", "true")]
    public Task AnExportedClassHoldsAJoinPrivately(string type, string value, string read, string expected) => PrintsAcrossAsync($$"""
        export class Box<B> { constructor(public b: B) {} }
        class Inner<T> { private f: {{type}}; constructor(v: T, private first: T) { this.f = {{value}}; } go(): string { const x = this.f; return "" + ({{read}}); } }
        export class C<T extends string | number> {
            private f: {{type}}; #g: {{type}}; private h: Inner<T>; private n: Inner<string>;
            constructor(v: T, private first = v) { this.f = {{value}}; this.#g = this.f; this.h = new Inner<T>(v, v); this.n = new Inner<string>("i", "i"); }
            private get p(): {{type}} { return this.f; }
            private pass(x: {{type}}): {{type}} { return x; }
            go(): string { const x = this.pass(this.p); return "" + ({{read}}) + " " + (x === this.#g) + " " + this.h.go() + " " + this.n.go(); }
        }
        """, """
        import { C } from "Lib/lib.ts";
        class Mine extends C<number> { e = 1; override go(): string { return super.go() + " " + this.e; } }
        console.log(new C<string>("s").go());
        console.log(new C(5).go());
        console.log(new Mine(6).go());
        """, $"{expected} true {expected} {expected}\n{expected} true {expected} {expected}\n{expected} true {expected} {expected} 1");

    // A private member may name a class that the library does not export. spec: CMP-OWNERSHIP-001(2)
    [Fact]
    public Task AnExportedClassHoldsAnUnexportedOne() => PrintsAcrossAsync("""
        class Node<K, V> { left?: Node<K, V>; right?: Node<K, V>; seen = new Map<K, V | undefined>(); constructor(public k: K, public v: V) {} }
        class Failure extends Error { constructor(public code: number) { super("m" + code); } }
        export class Tree<V> {
            private root: Node<string, V> | undefined; #last?: Failure;
            private put(n: Node<string, V> | undefined, k: string, v: V): Node<string, V> {
                if (!n) return new Node<string, V>(k, v);
                if (k === n.k) { this.#last = new Failure(4); n.v = v; } else if (k < n.k) n.left = this.put(n.left, k, v); else n.right = this.put(n.right, k, v);
                return n;
            }
            set(k: string, v: V): void { this.root = this.put(this.root, k, v); }
            get(k: string): V | undefined { let n = this.root; while (n !== undefined && n.k !== k) n = k < n.k ? n.left : n.right; return n?.v; }
            get last(): string { return this.#last ? this.#last.message : "-"; }
        }
        """, """
        import { Tree } from "Lib/lib.ts";
        class Named extends Tree<number> { name = "t"; }
        const t = new Named(); t.set("b", 2); t.set("a", 1); console.log(t.get("a"), t.get("b"), t.get("c"), t.last, t.name);
        t.set("a", 3); console.log(t.get("a"), t.last);
        """, "1 2 undefined - t\n3 m4");

    [Theory]
    [InlineData("static s(): number { return new C<string>(\"s\").f.length; }")]
    [InlineData("static s(): number { const { f } = new C<string>(\"s\"); return f.length; }")]
    [InlineData("static s(c: C<string>): number { let f: (string | undefined)[]; ({ f } = c); return f.length; }")]
    public Task AnExportedClassReadsItsPrivateGenericArray(string member)
    {
        var call = member.Contains("s(c:", StringComparison.Ordinal) ? "C.s(new C('s'))" : "C.s()";
        return PrintsAcrossAsync("export class C<T> { private f: (T | undefined)[]; constructor(v: T) { this.f = [v]; } " + member + " }",
            $"import {{ C }} from 'Lib/lib.ts'; console.log({call});", "1");
    }

    [Theory]
    [InlineData("function* g(): Generator<V> { yield xs; } for (const v of g()) console.log(v.length);", "1")]
    [InlineData("abstract class P { abstract get(): V; } class Q extends P { get(): number[] { return xs; } } console.log(new Q().get().length);", "1")]
    [InlineData("function f(v: V): number { return v.length; } const t: [number[]] = [xs]; console.log(f(...t));", "1")]
    [InlineData("const t: [number[]] = [xs]; const [v]: [V] = t; console.log(v.length);", "1")]
    [InlineData("console.log((xs as V).length);", "1")]
    [InlineData("const o = { a: new Map<string, number>(), b: \"t\" }; for (const k of [\"a\", \"b\"] as (\"a\" | \"b\")[]) console.log(typeof o[k]);", "object\nstring")]
    public async Task AConvertedValueCanBeRead(string use, string expected)
    {
        var run = await Toolchain.RunLevel4Async("interface V { readonly length: number } const xs: number[] = [1];\n" + use);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const m = new Map<string, V>(); m.set(\"a\", xs); console.log(m.size);")]
    [InlineData("const s = new Set<V>([xs]); console.log(s.size);")]
    public async Task AnUnverifiableCollectionElementViewIsRefused(string use)
    {
        var result = await Toolchain.CompileAsync("interface V { readonly length: number } const xs: number[] = [1];\n" + use);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("The source type is 'number[]' and the destination is 'V'", error.Message);
    }

    private static async Task PrintsAcrossAsync(string library, string source, string expected)
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", library))], [("app.ts", source)]);
        Assert.Equal(expected + "\n", run.StandardOutput + run.StandardError);
    }

    private static async Task PrintsAsync(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected.ReplaceLineEndings("\n") + "\n", run.StandardOutput + run.StandardError);
    }
}
