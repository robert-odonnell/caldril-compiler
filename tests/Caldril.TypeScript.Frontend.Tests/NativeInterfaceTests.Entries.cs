using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// An object literal or a dictionary where a native interface with only a string index signature is
// expected: the host makes the handle from a copy of the entries.
public sealed partial class NativeInterfaceTests
{
    private const string Entries = """
        export interface Size { readonly w: number; }
        /** @library gen */
        export interface Arguments { readonly [name: string]: number | string | Size | undefined; }
        /** @library gen */
        export declare const Arguments: { fromEntries(entries: readonly (readonly [string, number | string | Size])[]): Arguments; };
        /** @library gen */
        export interface Numbers { readonly [name: string]: number; }
        /** @library gen */
        export declare const Numbers: { fromEntries(entries: readonly (readonly [string, number])[]): Numbers; };
        /** @library gen */
        export interface IPart { compose(args: Arguments, text?: string): string; sum(values?: Numbers): number; }
        /** @library gen */
        export declare const Generators: { compose(part: IPart, args: Arguments): string; };
        /** @library gen */
        export declare const Log: { note(text: string): void; };
        const part = create<IPart>();

        """;

    // spec: CMP-NATIVE-001(2), CMP-NATIVE-001(4), CMP-NATIVE-003(1)
    [Fact]
    public async Task EntriesAreTheHostsStaticConversion()
    {
        var compiled = await Toolchain.CompileAsync("""
            /** @library gen
             * @namespace N */
            export interface Arguments { readonly [name: string]: number | undefined; }
            /** @library gen
             * @namespace N */
            export declare const Arguments: { fromEntries(entries: readonly (readonly [string, number])[]): Arguments; };
            /** @library gen
             * @namespace N */
            export interface IPart { compose(args: Arguments): void; }
            export function use(part: IPart): void { part.compose({ length: 10 }); }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(Natives(CaldrilPrograms.Read("NativeEntries")), Natives(compiled.Image!));
    }

    [Fact]
    public async Task LiteralsAndDictionariesAreCopiedToTheHost()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Entries + """
            Log.note(Generators.compose(part, { length: 10, "a b": "x", none: undefined, size: { w: 3 } }));
            const protoKey: string = "__proto__";
            Log.note(part.compose({ '': 1, [protoKey]: 2, constructor: 3, z: 4, a: 5 }));
            const key = "ke" + "y";
            Log.note(part.compose({ [key]: 1 }, "t") + part.compose({}));
            // A copy is made once every argument is evaluated.
            const open: Record<string, number> = { a: 1 };
            const box = { w: 1 };
            function change(): string { open["a"] = 2; open["b"] = 3; box.w = 9; return "changed"; }
            Log.note(part.compose(open, change()));
            box.w = 1;
            Log.note(part.compose({ box }, change()));
            const mixed: Record<string, number | undefined> = { a: undefined, c: 4 };
            Log.note(part.compose(mixed));
            const maybe: Record<string, number> | undefined = open["a"] > 100 ? undefined : open;
            Log.note(`${part.sum(maybe)} ${part.sum()} ${part.sum(undefined)} ${part.sum({ x: 5 })}`);
            function defaulted(values?: Record<string, number>): number { return part.sum(values ?? { d: 6 }) + part.sum(values ?? {}); }
            Log.note(`${defaulted()} ${defaulted(open)}`);
            // A literal is nobody else's, so it can be kept.
            const kept: Numbers = { p: 7, q: 8 };
            const all: readonly Numbers[] = [kept, { r: 9 }];
            function made(flag: boolean): Numbers { return flag ? { s: 1 } : kept; }
            Log.note(`${kept["q"]} ${all.map(each => part.sum(each)).join()} ${part.sum(made(true))} ${part.sum(made(false))}`);
            """, (GenLibrary(lines), 0));
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "length=10,a b='x',size=main.ts.Size{w=3}", "=1,__proto__=2,constructor=3,z=4,a=5", "key=1", "a=2,b=3", "box=main.ts.Size{w=9}", "c=4", "5 -1 -1 5", "6 10", "8 15,9 1 15",
        ], lines);
    }

    // The host's own handles are passed as they are, and such a program does not import the conversion.
    [Fact]
    public async Task AProgramWithoutEntriesImportsNoConversion()
    {
        var compiled = await Toolchain.CompileAsync(Entries + "export function use(args: Arguments): string { return part.compose(args); }");
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.DoesNotContain(compiled.Image!.Imports.OfType<ModuleImport.Native>(), static native => native.Symbol.EndsWith("fromEntries", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AHostWithoutTheConversionRefusesTheProgram()
    {
        var gen = new RillNativeLibrary("gen", 1);
        gen.Interface("IPart", create: call => call.Return(call.NewHost(call.ResultType, 1))).Method("IPart.compose", call => call.Return(call.NewString("")));
        var refused = await Assert.ThrowsAsync<RillException>(() => LoadAsync(Entries + "part.compose({ a: 1 });", (gen, 0)));
        Assert.Contains("Arguments.fromEntries", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const n: Numbers = open;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s: { n: Numbers } = { n: open };", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t: Numbers[] = [open];", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(): Numbers { return open; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(n: Numbers): void {} f(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all.push(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Map<string, Numbers>(); m.set('a', open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Map<string, Numbers>([['a', open]]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Set<Numbers>([open]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all.fill(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all[0] = open;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; class C { n: Numbers = open; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; class C { constructor(readonly n: Numbers) {} } new C(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(n: Numbers = open): void {} f();", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(d?: Numbers): Numbers { return d ?? open; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function id<T>(v: T): T { return v; } id<Numbers>(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; async function f(): Promise<Numbers> { return open; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const p: Promise<Numbers> = Promise.resolve(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function* g(): Generator<Numbers> { yield open; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = { n: open }; const t: { n: Numbers } = s;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = { n: open }; const t: { n: Numbers } = { ...s };", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = [open]; const t: readonly Numbers[] = [...s];", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const f: () => Numbers = () => open;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = { n: open }; const { n }: { n: Numbers } = s;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const r: Record<string, Numbers> = { x: open };", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; part.sum(all.length > 0 ? all[0] : open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t = all.concat([open]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t = all.map((_): Numbers => open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all.unshift(open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t = all.reduce<Numbers>((x) => x, open);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; part.sum(...[open]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t: [Numbers] = [open];", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = [open]; const t: readonly Numbers[] = s;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const f: (n: typeof open) => void = (n: Numbers) => {};", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const n: Numbers = fixed;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s: { n: Numbers } = { n: fixed };", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t: Numbers[] = [fixed];", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(): Numbers { return fixed; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(n: Numbers): void {} f(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all.push(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Map<string, Numbers>(); m.set('a', fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Map<string, Numbers>([['a', fixed]]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Set<Numbers>([fixed]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all.fill(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all[0] = fixed;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; class C { n: Numbers = fixed; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; class C { constructor(readonly n: Numbers) {} } new C(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(n: Numbers = fixed): void {} f();", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function f(d?: Numbers): Numbers { return d ?? fixed; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function id<T>(v: T): T { return v; } id<Numbers>(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; async function f(): Promise<Numbers> { return fixed; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const p: Promise<Numbers> = Promise.resolve(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; function* g(): Generator<Numbers> { yield fixed; }", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = { n: fixed }; const t: { n: Numbers } = s;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = { n: fixed }; const t: { n: Numbers } = { ...s };", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = [fixed]; const t: readonly Numbers[] = [...s];", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const f: () => Numbers = () => fixed;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = { n: fixed }; const { n }: { n: Numbers } = s;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const r: Record<string, Numbers> = { x: fixed };", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; part.sum(all.length > 0 ? all[0] : fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t = all.concat([fixed]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t = all.map((_): Numbers => fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; all.unshift(fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t = all.reduce<Numbers>((x) => x, fixed);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; part.sum(...[fixed]);", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const t: [Numbers] = [fixed];", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const s = [fixed]; const t: readonly Numbers[] = s;", "is made from an object")]
    [InlineData("const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const f: (n: typeof fixed) => void = (n: Numbers) => {};", "is made from an object")]
    [InlineData("const fixed = { a: 1 }; part.sum(fixed);", "is made from an object")]
    [InlineData("const n = { a: 1 } satisfies Numbers;", "is made from an object")]
    [InlineData("const n = { n: { a: 1 } } satisfies { n: Numbers };", "is made from an object")]
    [InlineData("const n = [{ a: 1 }] satisfies Numbers[];", "is made from an object")]
    [InlineData("part.sum(...[{ a: 1 }]);", "is made from an object")]
    [InlineData("function g(...n: Numbers[]): void {} g(...[{ a: 1 }]);", "is made from an object")]
    [InlineData("function f(o?: Record<string, number>): void { part.compose(o ?? { a: 'x' }); }", "is copied as the dictionary beside it")]
    [InlineData("function f(o?: Record<string, number>): void { const n: Numbers = o ?? { a: 1 }; }", "only as an argument of a native method")]
    [InlineData("const flags: Record<string, boolean> = {}; part.sum(flags);", null)]
    [InlineData("part.sum({ a: true });", null)]
    [InlineData("part.compose({ a: [1] });", null)]
    [InlineData("class P { a = 1; } part.sum(new P());", null)]
    [InlineData("const n = { a: 1 } as Numbers;", "A native handle is not converted to or from another type")]
    public async Task EntriesAreCopiedOnlyWhereNothingCanChangeThem(string source, string? message)
    {
        // An object with fixed fields and a dictionary have advice of their own where the interface takes named values.
        var compiled = await Toolchain.CompileAsync(Entries + source);
        Assert.False(compiled.Succeeded, source);
        if (message is not null)
            Assert.Contains(compiled.Diagnostics.Items, error => error.Message.Contains(message, StringComparison.Ordinal) ||
                message == "is made from an object" && (error.Message.StartsWith("An object with fixed fields is not converted to the native interface", StringComparison.Ordinal) ||
                    error.Message.StartsWith("A dictionary is copied to the host's", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AValueOfAnotherTypeIsRefusedAtItsMember()
    {
        const string source = Entries + "part.sum({ a: 1, bad: true });";
        var compiled = await Toolchain.CompileAsync(source);
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, error => error.Span.Start == source.IndexOf("bad", StringComparison.Ordinal) &&
            error.Message.Contains("Type 'boolean' is not assignable to type 'number'", StringComparison.Ordinal));
    }

    // An interface that does not declare the conversion, or not this one, takes no object; the message has it.
    [Theory]
    [InlineData("")]
    [InlineData("/** @library a */ export declare const Bag: { fromEntries(entries: readonly (readonly [string, number])[]): Bag; };")]
    [InlineData("/** @library a */ export declare const Bag: { fromEntries(entries: readonly (readonly [string, number | string])[]): void; };")]
    [InlineData("/** @library a */ export declare const Bag: { fromEntries(): Bag; };")]
    public async Task TheConversionIsDeclared(string statics) => await Refused($$"""
        /** @library a */
        export interface Bag { readonly [name: string]: number | string | undefined; }
        {{statics}}
        /** @library a */
        export interface IPart { take(bag: Bag): void; }
        create<IPart>().take({ a: 1 });
        """, "with the same tags: 'export declare const Bag: { fromEntries(entries: readonly (readonly [string, string | number])[]): Bag; };'");

    private static RillNativeLibrary GenLibrary(List<string> lines)
    {
        var made = new List<string>();
        var sums = new List<double>();
        var gen = new RillNativeLibrary("gen", 1);
        gen.Interface("IPart", create: call => call.Return(call.NewHost(call.ResultType, 1000)))
            .Method("IPart.compose", call => call.Return(call.NewString(made[(int)call.HostId(call.Argument(1)) - 1])))
            .Method("IPart.sum", call => call.Return(RillValue.FromDouble(call.Argument(1).IsNull ? -1 : sums[(int)call.HostId(call.Argument(1)) - 501])));
        gen.Interface("Generators").Method("Generators.compose", call => call.Return(call.NewString(made[(int)call.HostId(call.Argument(1)) - 1])));
        gen.Interface("Log").Method("Log.note", call => lines.Add(call.ReadString(call.Argument(0))!));
        gen.Interface("Arguments").Method("Arguments.fromEntries", call =>
        {
            var pair = call.Types.Items(call.ArgumentType(0))[0];
            made.Add(string.Join(",", Enumerable.Range(0, call.Length(call.Argument(0))).Select(at => call.Element(call.Argument(0), at)).Select(entry =>
                $"{call.ReadString(call.Field(entry, pair, 0))}={NativeCrossingTests.Show(call, call.Field(entry, pair, 1), call.Types.Items(pair)[1])}")));
            call.Return(call.NewHost(call.ResultType, (ulong)made.Count));
        });
        gen.Interface("Numbers")
            .Method("Numbers.fromEntries", call =>
            {
                var pair = call.Types.Items(call.ArgumentType(0))[0];
                sums.Add(Enumerable.Range(0, call.Length(call.Argument(0))).Sum(at => call.Field(call.Element(call.Argument(0), at), pair, 1).AsDouble()));
                call.Return(call.NewHost(call.ResultType, (ulong)sums.Count + 500));
            })
            .Method("Numbers.get", call => call.Return(RillValue.FromDouble(call.ReadString(call.Argument(1)) == "q" ? 8 : 7)));
        return gen;
    }
}
