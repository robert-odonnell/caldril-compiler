namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TypedArrayTests
{
    [Fact]
    public async Task Uint32FromLengthSuppliesUndefinedAndTheIndexThenConvertsEachResult()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const seen: number[] = [];
            const length = 3;
            const a = Uint32Array.from({ length }, (value, i) => {
                if (value === undefined) seen.push(i);
                return i - 1;
            });
            console.log(seen.join(), a.join());
            console.log(Uint32Array.from({ length: 0 }, () => 42).length, Uint32Array.from([], x => x).length);
            console.log(Uint32Array.from({ length: 1, 0: 7 }, x => x + 1)[0]);
            console.log(Uint32Array.from({ length: -1 }, () => 0).length);
            """);
        Assert.Equal("0,1,2 4294967295,0,1\n0 0\n8\n0\n", run.StandardOutput);
    }

    [Fact]
    // spec: INTRINSIC-013(5)
    public async Task SubarrayAliasesSliceCopiesAndOverlappingSetUsesOriginalValues()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const a = Uint8Array.of(1, 2, 3, 4, 5, 6);
            const b = a.subarray(1, 4);
            const c = b.slice();
            b[0] = 7;
            console.log(a[1], c[0], a === b, a.buffer === b.buffer, b.buffer === c.buffer);
            a.set(a.subarray(0, 4), 2);
            console.log(a.join());
            const wide = new Uint16Array(a.buffer, 0, 3);
            wide.set(a.subarray(0, 3));
            console.log(a.join());
            c.fill(9, 1).copyWithin(0, 1);
            console.log(c.join());
            """);
        Assert.Equal("7 2 false true false\n1,7,1,7,3,4\n1,0,7,0,1,0\n9,9,9\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("-1", false)]
    [InlineData("0.5", false)]
    [InlineData("NaN", false)]
    [InlineData("2", false)]
    [InlineData("-1", true)]
    [InlineData("0.5", true)]
    [InlineData("NaN", true)]
    [InlineData("2", true)]
    // spec: CMP-HIL-005(6), INTRINSIC-013(4)
    public async Task MissingReadsTrapWritesDoNothingAndDataViewRangeErrorsAreCatchable(string index, bool write)
    {
        var access = write ? $"a[{index}] = 7;" : $"console.log(a[{index}]);";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            const a = new Uint8Array(2);
            a[1] = 77;
            const d = new DataView(a.buffer, 1, 1);
            try { d.setUint16(0, 65535); }
            catch (error) { console.log(error instanceof RangeError, d.getUint8(0), a[1]); }
            try { new DataView(a.buffer, 2).getUint8(0); }
            catch (error) { console.log(error instanceof RangeError); }
            {{access}}
            console.log(a.join());
            """, expectedTrap: write ? null : "InvalidArray");
        Assert.Equal(write ? 0 : 1, run.ExitCode);
        Assert.Equal("true 77 77\ntrue\n" + (write ? "0,77\n" : ""), run.StandardOutput);
    }

    [Fact]
    // spec: INTRINSIC-013(2)
    public async Task ConstructorsApplyToIndexAndCheckAlignment()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const bytes = new ArrayBuffer(6.9);
            console.log(bytes.byteLength, new Int16Array(bytes, 2.7, 1.9).byteOffset,
                        new Uint8Array(0.5).length, new Uint16Array(bytes, 6).length);
            console.log(Uint16Array.BYTES_PER_ELEMENT, new Uint16Array(bytes).BYTES_PER_ELEMENT, bytes.slice(1, -1).byteLength);
            try { new Uint16Array(bytes, 1); } catch (e) { console.log(e instanceof RangeError); }
            try { new Uint16Array(new ArrayBuffer(3)); } catch (e) { console.log(e instanceof RangeError); }
            try { new Uint8Array(-2); } catch (e) { console.log(e instanceof RangeError); }
            try { new DataView(bytes, 3, 4); } catch (e) { console.log(e instanceof RangeError); }
            """);
        Assert.Equal("6 2 0 0\n2 2 4\ntrue\ntrue\ntrue\ntrue\n", run.StandardOutput);
    }

    [Fact]
    // spec: INTRINSIC-013(3)
    public async Task ConversionsAndEndianOrderMatchExpectedBytes()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const clamped = new Uint8ClampedArray([-1, 1.5, 2.5, 256, NaN]);
            const signed = Int8Array.of(128, 256, -129);
            const float = Float32Array.of(-0, 16777217, NaN, Infinity);
            const data = new DataView(new ArrayBuffer(10), 1);
            data.setUint32(0, 0x01020304);
            data.setBigInt64(0, -2n, true);
            console.log(clamped.join(), signed.join(), 1 / float[0], float[1], isNaN(float[2]), float[3]);
            console.log(data.getBigInt64(0, true), data.getBigUint64(0, true));
            data.setUint32(1, 0x01020304);
            console.log(data.getUint32(1), data.getUint32(1, true), data.getUint8(1));
            const bits = new DataView(new ArrayBuffer(4));
            bits.setUint32(0, 0x7fc01234, true);
            const bytes = new Float32Array(bits.buffer).slice().buffer;
            console.log(new DataView(bytes).getUint32(0, true));
            """);
        Assert.Equal("0,2,2,255,0 -128,0,127 -Infinity 16777216 true Infinity\n-2n 18446744073709551614n\n16909060 67305985 1\n2143294004\n", run.StandardOutput);
    }

    // spec: INTRINSIC-013(2), CMP-HIL-007(2)
    [Fact]
    public async Task ABufferHasFixedLength()
    {
        const string source = "new ArrayBuffer(1, { maxByteLength: 2 });";
        var layout = await CompileDiagnostics.CheckAsync(source);
        Assert.Contains(layout.Items, d => d.Message.Contains("keeps the length that it is made with", StringComparison.Ordinal));
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.StartsWith("Caldril cannot yet compile buffer options.", Assert.Single(compilation.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-006(2,3)
    [Theory]
    [InlineData("new SharedArrayBuffer(1);")]
    [InlineData("Atomics.load(new Int32Array(1), 0);")]
    public async Task SharedMemoryAndAtomicsAreExcluded(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Using shared memory or atomic operations is not in Caldril at level 4. " +
            "Use ArrayBuffer and ordinary typed array operations. Copy or transfer data to the other isolate.", error.Message);
    }

    [Theory]
    [InlineData("new ArrayBuffer(1).transfer();", "ArrayBuffer.transfer")]
    [InlineData("new Float16Array(1);", "new Float16Array")]
    [InlineData("new Uint8Array(1).toLocaleString();", "Uint8Array.toLocaleString")]
    public async Task UnsupportedBuiltinsNameTheOperation(string source, string operation)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.StartsWith($"Caldril cannot yet compile {operation}.", Assert.Single(compilation.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-007(2)
    [Fact]
    public async Task JsonWritesTheEnumerableIndicesOfAByteView()
    {
        const string expression = "JSON.stringify(new Uint8Array(1))";
        var layout = await CompileDiagnostics.CheckAsync(expression + ";");
        Assert.Contains(layout.Items, d => d.Message.Contains("JSON.stringify does not write a Uint8Array", StringComparison.Ordinal));
        var run = await Toolchain.RunLevel4Async($"console.log({expression});");
        Assert.Equal((0, "{\"0\":0}\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-022(1)
    [Fact]
    public async Task ShadowedNamesRemainOrdinary()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            export {};
            class Uint8Array {
                size: number = 12;
            }
            console.log(new Uint8Array().size);
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("12\n", run.StandardOutput);
    }

    [Fact]
    // spec: CMP-OWNERSHIP-001(4)
    // spec: CMP-OWNERSHIP-002(3)
    public async Task ViewsKeepTheirIdentityInsideCarriersAndAcrossProjects()
    {
        string[] kinds = ["ArrayBuffer", "DataView", "Int8Array", "Uint8Array", "Uint8ClampedArray",
            "Int16Array", "Uint16Array", "Int32Array", "Uint32Array", "Float32Array", "Float64Array",
            "BigInt64Array", "BigUint64Array"];
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Buffers", [], ("views.ts",
            "export const fixed = Uint8Array.of(7);\n" +
            string.Join("\n", kinds.Select(kind => $"export function hold{kind}(value: {kind} | null): {kind} | null {{ return value; }}"))));
        var source = new List<string> {
            $"import {{ fixed, {string.Join(", ", kinds.Select(kind => "hold" + kind))} }} from \"Buffers/views.ts\";",
            "if (fixed[0] !== 7 || fixed !== holdUint8Array(fixed)) throw new Error(\"library initializer\");",
            "function hold<T>(value: T): T { return value; }",
            "const b = new ArrayBuffer(64);",
        };
        for (var i = 0; i < kinds.Length; i++)
        {
            var kind = kinds[i];
            var scalar = kind.StartsWith("Big", StringComparison.Ordinal) ? "1n" : "1";
            var input = kind == "ArrayBuffer" ? "b" : kind == "DataView" ? "new DataView(b)" : $"{kind}.of({scalar})";
            source.Add($$"""
                {
                    const value = {{input}};
                    const wrap: { view?: {{kind}} } = { view: hold(value) };
                    const { view } = wrap;
                    const { byteLength } = value;
                    if (byteLength !== value.byteLength) throw new Error("destructuring {{kind}}");
                    const cached = new Map<string, {{kind}} | null>();
                    cached.set("here", hold{{kind}}(view ?? null));
                    let erased: unknown = cached.get("here");
                    if (!(erased instanceof {{kind}}) || erased !== value) throw new Error("identity {{kind}}");
                    const weak = new WeakMap<{{kind}}, number>();
                    weak.set(value, 4);
                    if (weak.get(erased) !== 4) throw new Error("weak key {{kind}}");
                }
                """);
            if (i > 1)
                source.Add($$"""
                    {
                        const value = {{input}};
                        const [first] = value;
                        if (first !== {{scalar}} || [...value][0] !== {{scalar}}) throw new Error("spread {{kind}}");
                        for (const item of value) if (item !== first) throw new Error("iteration {{kind}}");
                    }
                    """);
        }
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", string.Join("\n", source))]);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    // spec: INTRINSIC-013(5)
    public async Task IterationAndCallbacksObserveLiveElementsAndSortingIsNumeric()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const a = Uint8Array.of(5, 20, 3);
            const out = a.map((value, index, original) => {
                if (index === 0) original[1] = 4;
                return value + 1;
            });
            console.log(out.join(), a.toSorted().join(), a.join());
            for (const [index, value] of a.entries()) console.log(index, value);
            console.log(a.filter(x => x > 3).join(), a.findLast(x => x > 3), a.reduce((s, x) => s + x, 1));
            console.log(Uint8Array.from(a, (x, i) => x + i).join(), a.toReversed().join(), a.with(-1, 7).join());
            let sum = 0;
            let item = 0;
            for (item of a) sum += item;
            function* numbers(): Generator<number, void, unknown> { yield 3; yield 260; }
            console.log(sum, Array.from(a).join(), new Uint8Array(numbers()).join(), Uint8Array.of(...a).join());
            function mapper(): (n: number) => number {
                a[0] = 7;
                return (n) => n * 2;
            }
            console.log(Uint8Array.from(a.values(), mapper()).join(), new Uint8Array(a.keys()).join());
            console.log(a.includes(a[0] = 9));
            const live = Array.from(a, (n, i) => {
                if (i === 0) a[1] = 99;
                return n;
            });
            console.log(live.join());
            """);
        Assert.Equal("6,5,4 3,4,5 5,4,3\n0 5\n1 4\n2 3\n5,4 4 13\n5,5,5 3,4,5 5,4,7\n12 5,4,3 3,4 5,4,3\n14,8,6 0,1,2\ntrue\n9,99,3\n", run.StandardOutput);
    }

    [Fact]
    // spec: INTRINSIC-013(1)
    public async Task BufferOperationsNeedNoCapability()
    {
        var compilation = await Toolchain.CompileAsync("""
            const buffer = new ArrayBuffer(4);
            const bytes = new Uint8Array(buffer);
            const words = new DataView(buffer);
            words.setUint16(1, 0x1234);
            if (bytes[1] !== 0x12 || bytes[2] !== 0x34 || Array.isArray(bytes))
                throw new Error("buffer invariant");
            """);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(BufferOperationsNeedNoCapability), [], grantConsole: false);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // The VM reads a view's kind, so a union needs no narrowing.
    [Fact]
    public async Task AUnionOfTypedArraysIsReadAndWrittenWithoutNarrowing()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function pick(n: number): Uint8Array | Uint16Array {
                return n > 0 ? new Uint8Array([5, 6]) : new Uint16Array([700, 800]);
            }
            for (const n of [0, 1]) {
                const view = pick(n);
                view[0] = 65537;
                view[1] += 1;
                console.log(view.length, view[0], view[1], view.byteLength, view.byteOffset, view.buffer.byteLength);
            }
            const first = (view?: Float32Array | Float64Array): string => `${view?.length} ${view?.[0]}`;
            console.log(first(), first(new Float32Array([1.5])));
            const size = (view: ArrayBufferView): number => view instanceof Uint8Array ? view[0] : view.byteLength + view.byteOffset;
            const buffer: ArrayBufferLike = new ArrayBuffer(4);
            console.log(size(new DataView(buffer, 1)), size(Uint8Array.of(9)));
            """);
        Assert.Equal("2 1 801 4 0 4\n2 1 7 2 0 2\nundefined undefined 1 1.5\n4 9\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function f(v: Uint8Array | Uint16Array): number { return [...v.keys()].length; } console.log(f(new Uint8Array(1)), f(new Uint16Array(3)));", "1 3")]
    [InlineData("console.log(Uint32Array.from({ length: 3 }, (x: number) => x).join());", "0,0,0")]
    [InlineData("console.log(Uint32Array.from({ length: 3 }).join());", "0,0,0")]
    [InlineData("console.log(Uint32Array.from({ length: 3, 1: 9 }, x => x).join());", "0,9,0")]
    public async Task UnionKeysAndArrayLikeInputsUseTheElementsProvided(string program, string expected)
    {
        var run = await Toolchain.RunLevel4Async(program);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnExtractedByteViewIteratorNeedsLowering()
    {
        var result = await Toolchain.CompileAsync("const it = new Uint8Array(1)[Symbol.iterator];");
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Contains("indexed access on a byte view", error.Message);
    }

    // spec: CMP-HIL-006(4)
    [Fact]
    public async Task AnOptionalLengthDoesNotSelectAConstructorOverload()
    {
        const string source = "const make = (length?: number): Uint8Array => new Uint8Array(length);";
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2769", error.ExternalCode);
        Assert.Equal(source.LastIndexOf("length", StringComparison.Ordinal), error.Span.Start);
        Assert.Equal("length".Length, error.Span.Length);
        Assert.Contains("number | undefined", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    // spec: INTRINSIC-013(2)
    public async Task AnOptionalLengthAndASetReadATypedArray()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const make = (length?: number): Uint8Array => new Uint8Array(length ?? 0);
            const part = (from?: number, count?: number): number => new Uint16Array(new ArrayBuffer(8), from, count).length;
            console.log(make().length, make(3).length, part(), part(2), part(2, 1), part(undefined, 2));
            console.log(new Set(new Uint8Array([1, 1, 2])).size);
            """);
        Assert.Equal("0 3 4 3 1 2\n2\n", run.StandardOutput);
    }
}
