using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(39,40)
    [Fact]
    public async Task HilAlternativesRecheckTheChosenBaseAndKeepTheOriginalSpans()
    {
        const string source = """
            class A { n = 3; }
            class B { n = 7; }
            const Parent = false ? A : B;
            class Child extends Parent {}
            console.log(new Child().n);
            """;
        var recording = new HilRecording();
        await CheckLinkedOutput(ImageOf(Rewritten(4, source, recording)), "7\n");
        var read = Assert.Single(recording.Program!.Modules[^1].Start.Body, op => op.Kind == OpKind.Read);
        Assert.Equal(source.IndexOf("new Child()", StringComparison.Ordinal), read.At.Start);
        Assert.Null(AtLevel(4, source).Image);
    }

    [Fact]
    public async Task HilAlternativesResetTheInnerCounterAndRetainBothBindings()
    {
        const string source = """
            again: for (var x = 3; x > 1; x--) {
                for (var y = 5; y < 8; y++) {
                    console.log(x, y);
                    if (y === 6) continue again;
                }
            }
            console.log(x, y);
            debugger;
            """;
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "3 5\n3 6\n2 5\n2 6\n1 6\n");
        Assert.Null(AtLevel(4, source).Image);
        Assert.Null(Rewritten(4, source, debug: true).Image);
    }

    [Theory]
    [InlineData("for (var i=0; i<0; i++) { for (var j=0; j<2; j++) {} } console.log(j);", "TS2454")]
    [InlineData("for (var i=0; i<3; i++) { break; for (var j=0; j<2; j++) {} } console.log(j);", "TS2454")]
    [InlineData("class A { n=1; } class B {} const T=false?A:B; class C extends T {} console.log(new C().n);", "TS2339")]
    [InlineData("class A { n=1; } class B { n=2; } const T=true?A:B; class C extends T {} console.log(new C().other);", "TS2339")]
    [InlineData("class A {} const T=true?A:Missing; class C extends T {}", "TS2304")]
    public void HilAlternativesPreserveUnprovedTypeScriptErrors(string source, string code)
    {
        var original = AtLevel(3, source);
        var revised = Rewritten(3, source);
        Assert.Null(revised.Image);
        var error = Assert.Single(original.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Contains(revised.Diagnostics.Items, d => d.ExternalCode == code && d.Span == error.Span);
    }

    // spec: CMP-HIL-006(23,24)
    [Fact]
    public async Task HilAlternativesPreservePrimitiveConversionsAndPrivateStorage()
    {
        const string source = """
            function same(x: string, n: number) { return x == (n as any); }
            function calc(x: string, y: boolean) { return (x as any) * (y as any); }
            console.log(same("01", 1), same("bad", 1), calc("5", true), calc("bad", false));
            console.log(("01" as any) == "1", ("0" as any) == false, (undefined as any) == null);
            console.log(Atomics.load(new Uint16Array(3), 2), new SharedArrayBuffer(23).byteLength);
            """;
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(4, source, recording));
        Assert.DoesNotContain(recording.Emitted, pair => pair.Op.Target is Target.Library
            { Name: "Atomics.load" or "SharedArrayBuffer" });
        Assert.Contains(recording.Emitted, pair => pair.Op.Target is Target.Library { Name: "Number" });
        Assert.Contains(recording.Emitted, pair => pair.Op.Target is Target.Library { Name: "ArrayBuffer" });
        await CheckLinkedOutput(app, "true false 5 NaN\nfalse true true\n0 23\n");
    }

    // spec: CMP-HIL-006(24). The receiver and index both have effects.
    [Fact]
    public async Task HilAlternativesReadASavedNumericPositionOnce()
    {
        const string source = """
            function data() { console.log("array"); return [4]; }
            function key(n: number) { console.log(n); return n; }
            function get(n: number) { const element = data()[key(n)]; return element + 3; }
            console.log(get(0), get(2));
            """;
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(4, source, recording));
        Assert.Contains(recording.Emitted, pair => pair.Op is { Kind: OpKind.ReadAt, Detail: "or absent" });
        await CheckLinkedOutput(app, "array\n0\narray\n2\n7 NaN\n");
    }

    // spec: CMP-HIL-006(25)
    [Fact]
    public async Task HilAlternativesObserveTheValueStoredThroughAnAlias()
    {
        const string source = """
            function record(n: number) {
                const record: {x: string} = {x: "ok"};
                const reference: {x: string | number} = record;
                console.log(typeof record.x);
                reference.x = n;
                console.log(typeof record.x, record.x);
            }
            record(12);
            """;
        var recording = new HilRecording();
        var app = ImageOf(Rewritten(4, source, recording));
        Assert.Single(recording.Emitted, pair => pair.Op.Target is Target.Library { Name: "Map" });
        await CheckLinkedOutput(app, "string\nnumber 12\n");
    }

    // spec: CMP-HIL-006(26,27,28)
    [Fact]
    public async Task HilAlternativesRetainMissingValuesAndArgumentSideEffects()
    {
        const string source = """
            function show(...items: unknown[]) { return arguments.length + "-" + arguments[0]; }
            console.log(show(), show(false));
            const a: [number, number] = [4, 7];
            a.shift();
            console.log(a.length, a[0], a[1]);
            const value: unknown = false;
            const f = value as (v: number) => void;
            function argument() { console.log("argument"); return 1; }
            try { f(argument()); } catch (error) { console.log((error as Error).name); }
            """;
        await CheckLinkedOutput(ImageOf(Rewritten(4, source)), "0-undefined 1-false\n1 7 undefined\nargument\nTypeError\n");
    }

    // spec: CMP-HIL-006(23,24,25,26,27,28,29,30,32,34,36,38,39)
    [Theory]
    [InlineData("function f(a: number[]) { const n = a[5]; console.log(n); return n + 1; }")]
    [InlineData("function f(o: Record<string, number>, k: string) { return o[k] + 1; }")]
    [InlineData("function f(x: unknown) { return (x as any) == 7; }")]
    [InlineData("const x = { valueOf() { console.log(1); return 2; } }; console.log((x as any) * 2);")]
    [InlineData("const b = new SharedArrayBuffer(1); console.log(b.byteLength, b);")]
    [InlineData("const n = new Int8Array(2); console.log(Atomics.load(n, 0), n);")]
    [InlineData("const o: {x: string} = {x: 'ok'}; const p: {x: string | number} = o; p.x = 1; console.log(o.x.toUpperCase());")]
    [InlineData("const o: {readonly x: number} = {x: 1}; const p: {x: number} = o; p.x = 2; export { p };")]
    [InlineData("function f(...a: unknown[]) { a.pop(); return arguments.length; }")]
    [InlineData("function f(a: string, ...rest: unknown[]) { return arguments.length; }")]
    [InlineData("const a: [number, number] = [4, 8]; a.pop(); console.log(a[1].toFixed());")]
    [InlineData("const a = [3]; a[3] = 2; console.log(2 in a);")]
    [InlineData("try { throw { name: 'plain' }; } catch (e) { console.log((e as Error).name); }")]
    [InlineData("const save = async () => { await null; throw new Error('fail'); }; save();")]
    [InlineData("const t = { id: 1, then(done: (v: string) => void) { console.log('effect'); done('ok'); } }; const p: {readonly id: number} = t; console.log(await Promise.resolve(p));")]
    [InlineData("const a = { get x() { return 2; } }; export { a };")]
    [InlineData("function read(s: string) { const x = JSON.parse(s); return x.n; }")]
    [InlineData("class C { f() { return 1; } } const c = new C(); c.f = () => 2; export { c };")]
    [InlineData("class A {} class B {} const Parent = Date.now() > 1 ? A : B; class Child extends Parent {}")]
    [InlineData("const make = () => class { n = 0; }; export const result = make();")]
    public void HilAlternativesDeclineWhenTheProofDoesNotHold(string source)
    {
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, diagnostic => diagnostic.Refusal == DiagnosticRefusal.OutOfProfile);
    }
}
