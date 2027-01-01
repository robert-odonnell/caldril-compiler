using System.Globalization;
using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// A plain object passed to a native method's parameter of type 'object', whose fields the host
// reads by name (profile section 8.9), and what a program sees when the host refuses a call.
public sealed class NativeObjectTests
{
    private const string Kernel = """
        /** @library test.values */
        export interface Values { text(): string; }
        /** @library test.values */
        export declare const Values: {
            fromSource(values: object): Values;
            maybe(values?: object): string;
        };

        """;

    [Fact]
    public async Task TheHostReadsAnObjectsFieldsByName()
    {
        Assert.Equal(
        [
            "{width: 40, name: lid, on: True}",
            "{a: 1, c: -, b: -}",   // an omitted field is absent, after the written ones
            "{a: 1, b: True, c: x}",
            "{size: {x: 1, y: 2}, at: [1,2.5], tags: [a,b], flags: [True,False], holes: [1,-], points: [{x: 1, y: 2},{x: 3, y: 4}], grid: [[1],[2,3]]}",
            "{part: {width: 40, name: lid, on: True}}",
            "{width: 40, name: lid, on: True}",
            "{kind: round, r: 2}",
            "{kind: square, side: 3}",
            "{value: 7}",
            "{one: 1, two: 2}",
            "{}",
            "nothing",
            "{a: 3}",
        ], await RunAsync("""
            const show = (values: object) => { console_(Values.fromSource(values).text()); };
            function console_(text: string): void { Values.maybe({ line: text }); }
            const lid = Values.fromSource({ width: 40, name: "lid", on: true });
            console_(lid.text());

            interface Options { a: number; b?: boolean; c: string | null }
            const some: Options = { a: 1, c: null };
            const all: Options = { a: 1, b: true, c: "x" };
            console_(Values.fromSource(some).text());
            console_(Values.fromSource(all).text());

            const holes: (number | undefined)[] = [1, undefined];
            console_(Values.fromSource({ size: { x: 1, y: 2 }, at: [1, 2.5], tags: ["a", "b"], flags: [true, false], holes,
                points: [{ x: 1, y: 2 }, { x: 3, y: 4 }], grid: [[1], [2, 3]] }).text());
            const held = { part: lid };
            console_(Values.fromSource(held).text());
            console_(held.part.text());

            type Form = { kind: "round"; r: number } | { kind: "square"; side: number };
            const forms: Form[] = [{ kind: "round", r: 2 }, { kind: "square", side: 3 }];
            for (const form of forms) console_(Values.fromSource(form).text());

            interface Cell<T> { value: T }
            const cell: Cell<number> = { value: 7 };
            console_(Values.fromSource(cell).text());
            show({ one: 1, two: 2 });
            show({});
            console_(Values.maybe());
            console_(Values.maybe({ a: 3 }));
            """));
    }

    // Only a plain object has a type the host knows: one it was given as an 'object' is its to refuse.
    [Theory]
    [InlineData("class Box { width = 1; }\nconst value: object = new Box();")]
    [InlineData("class Box { width = 1; }\nconst value: { width: number } = new Box();")]
    [InlineData("const value: object = Values.fromSource({ a: 1 });")]
    [InlineData("const value: object = [1, 2];")]
    [InlineData("const value: object = () => 1;")]
    [InlineData("const value: object = new Map<string, number>();")]
    public async Task TheHostFindsNoPlainObjectInAnythingElse(string value)
    {
        var exit = await RunToExitAsync(value + "\nValues.fromSource(value);", []);
        Assert.Equal((RillExitStatus.Trapped, "NativeFailed"), (exit.Status, exit.TrapName));
        Assert.Contains("not a plain object", exit.Report, StringComparison.Ordinal);
    }

    // spec: VM-NATIVE-003(3), VM-TRAP-002. A host's refusal ends the run: no 'catch' or 'finally' sees it.
    [Fact]
    public async Task AHostsRefusalEndsTheRunWithItsMessage()
    {
        var lines = new List<string>();
        var exit = await RunToExitAsync("""
            const bad: object = [1];
            try { Values.maybe({ line: "before" }); Values.fromSource(bad); }
            catch { Values.maybe({ line: "caught" }); }
            finally { Values.maybe({ line: "finally" }); }
            """, lines);
        Assert.Equal((RillExitStatus.Trapped, "NativeFailed"), (exit.Status, exit.TrapName));
        Assert.Contains("not a plain object", exit.Report, StringComparison.Ordinal);
        Assert.Equal(["before"], lines);
    }

    [Theory]
    [InlineData("Values.fromSource([1]);", "The argument is of type 'number[]', but the host reads the fields of a plain object")]
    [InlineData("class C { x = 1; }\nValues.fromSource(new C());", "The argument is of type 'C'")]
    [InlineData("Values.fromSource(() => 1);", "but the host reads the fields of a plain object")]
    [InlineData("Values.fromSource(new Map<string, number>());", "but the host reads the fields of a plain object")]
    [InlineData("const r: Record<string, number> = { a: 1 };\nValues.fromSource(r);", "but the host reads the fields of a plain object")]
    [InlineData("Values.fromSource(undefined);", null)]
    [InlineData("Values.fromSource(1);", null)]
    [InlineData("function f(v: Values): void { Values.fromSource(v); }", null)]
    [InlineData("Values.fromSource({ f() { return 1; } });", "The field 'f' is of type")]
    [InlineData("Values.fromSource({ a: { f: () => 1 } });", "The field 'a.f' is of type")]
    [InlineData("Values.fromSource({ a: [{ m: new Map<string, number>() }] });", "The field 'a.m' is of type")]
    [InlineData("class C { x = 1; }\nValues.fromSource({ c: new C() });", "The field 'c' is of type 'C'")]
    [InlineData("function f(x: number | string): void { Values.fromSource({ x }); }", "The field 'x' is of type")]
    [InlineData("function f(x: unknown): void { Values.fromSource({ x }); }", "The field 'x' is of type 'unknown'")]
    [InlineData("class C { x = 1; }\nValues.maybe(new C());", "The argument is of type 'C'")]
    [InlineData("const all: [object] = [{ a: 1 }];\nValues.fromSource(...all);", "pass it by itself, not in a spread")]
    public async Task WhatTheHostCannotReadIsRefused(string source, string? message) => await NativeInterfaceTests.Refused(Kernel + source, message);

    [Fact]
    public async Task AnObjectIsAParameterOnly() => await NativeInterfaceTests.Refused(
        "/** @library a */ export declare const S: { f(): object; };", "'object' crosses only as the type of a parameter");

    // Profile section 5, Tagged calls: a tag is a call, so an object it passes is read as an argument is.
    [Fact]
    public async Task ATagCanCallANativeMethod()
    {
        Assert.Equal(["[a,b] {x: 1}"], await RunAsync("""
            /** @library test.values */
            export declare const Tags: { made(pieces: readonly string[], value: object): void; };
            Tags.made`a${{ x: 1 }}b`;
            """));
        await NativeInterfaceTests.Refused(Kernel + "const tag = Values.maybe;", "names the static methods of a native interface");
    }

    // Caldril's 'fn fromSource(values: object)', and no type is named to the host without one.
    [Fact]
    public async Task ItsImportIsTheOneARillModuleMakes()
    {
        var compiled = await Toolchain.CompileAsync(Kernel.Replace("test.values", "test.values\n * @namespace Test", StringComparison.Ordinal) +
            "const other = { b: 1 };\nValues.fromSource({ a: other.b });");
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        Assert.Equal(NativeInterfaceTests.Natives(CaldrilPrograms.Read("NativeObject")), NativeInterfaceTests.Natives(compiled.Image!));
        Assert.Equal(2, compiled.Image!.NativeTypes.Length);

        var without = await Toolchain.CompileAsync("/** @library a */ export declare const S: { f(x: number): void; };\nconst o = { x: 1 };\nS.f(o.x);");
        Assert.True(without.Succeeded, TypeScriptProjects.Describe(without));
        Assert.Empty(without.Image!.NativeTypes);
    }

    private static async Task<List<string>> RunAsync(string source)
    {
        var lines = new List<string>();
        var exit = await RunToExitAsync(source, lines);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        return lines;
    }

    private static async Task<RillExit> RunToExitAsync(string source, List<string> lines)
    {
        var texts = new List<string>();
        var library = new RillNativeLibrary("test.values", 1);
        library.Interface("Values")
            .Method("Values.text", call => call.Return(call.NewString(texts[(int)call.HostId(call.Argument(0)) - 1])), slots: "s:o")
            .Method("Values.fromSource", call =>
            {
                texts.Add(Describe(call, call.Argument(0)));
                call.Return(call.NewHost(call.ResultType, (ulong)texts.Count));
            }, slots: "o:o")
            // An object with one field 'line' is the program's output.
            .Method("Values.maybe", call =>
            {
                var given = call.Argument(0);
                var text = given.Cell == 0 ? "nothing" : Describe(call, given);
                if (text.StartsWith("{line: ", StringComparison.Ordinal))
                    lines.Add(text["{line: ".Length..^1]);
                call.Return(call.NewString(text));
            }, slots: "s:o");
        library.Interface("Tags").Method("Tags.made", call => lines.Add(
            $"[{string.Join(",", Enumerable.Range(0, call.Length(call.Argument(0))).Select(i => call.ReadString(call.Element(call.Argument(0), i))))}] {Describe(call, call.Argument(1))}"));
        using var machine = await NativeInterfaceTests.LoadAsync(Kernel + source, (library, 0));
        return machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);

        string Describe(RillNativeCall call, RillValue value)
        {
            var type = call.TypeOf(value);
            if (type == RillType.None || call.Types.Kind(type) is not (RillTypeKind.Class or RillTypeKind.Record))
                throw new RillNativeException("not a plain object");
            var fields = call.Types.Items(type);
            return "{" + string.Join(", ", fields.Select((field, index) =>
                $"{call.Types.FieldName(type, index)}: {Text(call, call.Field(value, type, index), field)}")) + "}";
        }

        string Text(RillNativeCall call, RillValue value, RillType type)
        {
            var nullable = call.Types.IsNullable(type);
            if (nullable && value.Cell == 0)
                return "-";
            switch (call.Types.Kind(type))
            {
                case RillTypeKind.F64: return (nullable ? call.Unbox(value) : value).AsDouble().ToString(CultureInfo.InvariantCulture);
                case RillTypeKind.Bool: return (nullable ? call.Unbox(value) : value).AsBoolean().ToString();
                case RillTypeKind.String: return call.ReadString(value)!;
                case RillTypeKind.Native: return texts[(int)call.HostId(value) - 1];
                case RillTypeKind.Array:
                    return "[" + string.Join(",", Enumerable.Range(0, call.Length(value)).Select(i => Text(call, call.Element(value, i), call.Types.Items(type)[0]))) + "]";
                default: return Describe(call, value);
            }
        }
    }
}
