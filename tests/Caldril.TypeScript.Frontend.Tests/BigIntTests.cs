namespace Caldril.TypeScript.Frontend.Tests;

public sealed class BigIntTests
{
    [Fact]
    public async Task OperatorsAndRadicesPreserveEveryLimb()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let value = 0xFFFF_FFFFn + 0b1n;
            value *= 0o10n;
            value += 13n;
            console.log(value, value / -8n, value % -8n, -value / 8n, -value % 8n);
            console.log((-3n) ** 5n, ~value, (value & 255n), (value | 255n), (value ^ 15n));
            console.log(-value >> 32n, -value << -32n, 1n << 64n, 1n >> -64n);
            const before = value++;
            const after = --value;
            console.log(before === after, value !== after, value.toString(16), value.toString(2));
            console.log(String(5n), `${5n}`, "value=" + 5n, 5n + " units");
            """);
        Assert.Equal("""
            34359738381n -4294967297n 5n -4294967297n -5n
            -243n -34359738382n 13n 34359738623n 34359738370n
            -9n -9n 18446744073709551616n 18446744073709551616n
            true false 80000000d 100000000000000000000000000000001101
            5 5 value=5 5 units
            """.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task BigIntConversionsAndMixedComparisonsPreservePrecision()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const huge = 9_007_199_254_740_993n;
            console.log(huge > 9007199254740992, 9007199254740992 < huge, huge <= 9007199254740992);
            console.log(huge < NaN, NaN <= huge, huge >= NaN, NaN > huge);
            console.log(1n < 1.25, -1n > -1.25, 0n >= -0, huge < Infinity);
            console.log(BigInt(true), BigInt(false), BigInt("  0xFf "), BigInt("0o777"), BigInt("0b11"), BigInt(1048576));
            console.log(Number(huge), Number(huge + 2n), Number(1n << 1024n));
            console.log(BigInt.asUintN(64, -1n), BigInt.asIntN(64, 0xffffffffffffffffn), BigInt.asIntN(0, 17n));
            console.log((1n << 1_048_575n) >> 1_048_575n);
            try { BigInt("0xGG"); } catch (err) { console.log(err instanceof SyntaxError); }
            try { BigInt(1.5); } catch (err) { console.log(err instanceof RangeError); }
            try { 1n / 0n; } catch (err) { console.log(err instanceof RangeError); }
            try { 2n ** -1n; } catch (err) { console.log(err instanceof RangeError); }
            try { 1n << 1_048_576n; } catch (err) { console.log(err instanceof RangeError); }
            try { (1n).toString(37); } catch (err) { console.log(err instanceof RangeError); }
            """);
        Assert.Equal("""
            true true false
            false false false false
            true true true true
            1n 0n 255n 511n 3n 1048576n
            9007199254740992 9007199254740996 Infinity
            18446744073709551615n -1n 0n
            1n
            true
            true
            true
            true
            true
            true
            """.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task ErasedAndGenericCarriersCompareAndHashByValue()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Box { value: bigint = 4n; }
            function equal<T>(a: T, b: T): boolean { return a === b; }
            function name(value: unknown): string {
                if (typeof value === "bigint") return `${value + 1n}`;
                return typeof value;
            }
            function same(a: unknown, b: unknown): boolean { return a === b; }
            function key(a: number | string | bigint | null | Box): unknown { return a; }
            const p: [bigint, string] = [BigInt("4"), "four"];
            const c = new Box();
            const dict: Record<string, bigint> = { x: c.value };
            const values: bigint[] = [p[0]];
            const empty = new Array<bigint>(2).fill(0n);
            const set = new Set<bigint>();
            const map = new Map<bigint | number, string>();
            set.add(dict["x"]!);
            map.set(c.value, p[1]);
            map.set(4, "number");
            const capture = () => c.value;
            console.log(values.includes(BigInt("4")), values.indexOf(BigInt("4")), set.has(BigInt("4")), set.size, empty.join(","));
            console.log(map.get(BigInt("4")), map.get(4), equal(capture(), BigInt("4")));
            console.log(same(key(4n), key(BigInt("4"))), same(key(4n), key(4)),
                name(capture()), name("4"), name(null), name(c));
            """);
        Assert.Equal("true 0 true 1 0,0\nfour number true\ntrue false 5 string object object\n", run.StandardOutput);
    }

    [Fact]
    public async Task ObjectsOptionalsGeneratorsAndTasksCarryBigints()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Pair { x?: bigint; y: bigint | null }
            const literal = { a: 1n, b: 2n };
            literal.a += literal.b;
            literal.a++;
            const pair: Pair = { y: null };
            console.log(literal.a, literal.b, pair.x === undefined, pair.y === null);
            pair.x = 3n;
            pair.y = 3n;
            console.log(pair.x === pair.y, (pair.x ?? 5n) + 1n);
            class Counter {
                static readonly mask = (1n << 64n) - 1n;
                #value = 0n;
                next(): bigint { this.#value += 1n; return this.#value & Counter.mask; }
            }
            const counter = new Counter();
            counter.next();
            console.log(Counter.mask, counter.next());
            function* fibonacci(): Generator<bigint> {
                let a = 0n, b = 1n;
                while (a < 1_000_000_000_000_000_000_000n) { yield a; [a, b] = [b, a + b]; }
            }
            let last = 0n;
            for (const value of fibonacci()) last = value;
            console.log(last);
            async function twice(value: bigint): Promise<bigint> { return value * 2n; }
            console.log(await twice(21n));
            switch (literal.a) { case 4n: console.log("four"); break; default: console.log("other"); }
            console.log([3n, 1n, 2n].sort((a, b) => a < b ? -1 : a > b ? 1 : 0).join(), [1n, 2n].map(x => x * x).join());
            console.log(9_007_199_254_740_991n, 9_007_199_254_740_992n, 0x1f_ffff_ffff_ffffn, 0x20_0000_0000_0001n);
            """);
        Assert.Equal("""
            4n 2n true true
            true 4n
            18446744073709551615n 2n
            927372692193078999176n
            42n
            four
            1,2,3 1,4
            9007199254740991n 9007199254740992n 9007199254740991n 9007199254740993n
            """.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task LinkedBigintsAndSplitMix64()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "BigIntProducer", [], ("values.ts", """
            const mask = (1n << 64n) - 1n;
            export function splitMix64(seed: bigint, draw: number): bigint {
                let z = (seed + (BigInt(draw) + 1n) * 0x9e3779b97f4a7c15n) & mask;
                z = ((z ^ (z >> 30n)) * 0xbf58476d1ce4e5b9n) & mask;
                z = ((z ^ (z >> 27n)) * 0x94d049bb133111ebn) & mask;
                return z ^ (z >> 31n);
            }
            """));
        var compilation = await Toolchain.CompileProjectAsync("app.ts", [library.Module], ("app.ts", """
            import { splitMix64 } from "BigIntProducer/values.ts";
            console.log(splitMix64(0n, 0).toString(16));
            """));
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(LinkedBigintsAndSplitMix64), [library.Path]);
        Assert.Equal("e220a8397b1dcdaf\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("a / z", "Division by zero.")]
    [InlineData("a % z", "Division by zero.")]
    [InlineData("a ** -a", "A bigint exponent must not be negative.")]
    [InlineData("a ** 1_048_576n", "Bigint magnitude too large.")]
    [InlineData("a << 1_048_576n", "Bigint magnitude too large.")]
    public async Task AFailedOperationSaysWhatFailed(string expression, string message)
    {
        var run = await Toolchain.CompileAndRunAsync(
            $"const [a, z] = [2n, 0n]; try {{ console.log({expression}); }} catch (e) {{ if (e instanceof RangeError) console.log(e.message); }}");
        Assert.Equal(message + "\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task JsonRejectsBigIntWhenItReachesTheValue()
    {
        var run = await Toolchain.RunLevel4Async("""
            try { console.log(JSON.stringify({ values: [1n] })); }
            catch (e) { console.log(e instanceof TypeError); }
            """);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("console.log(1n + 1);")]
    [InlineData("console.log(1n >>> 1n);")]
    [InlineData("console.log(+1n);")]
    [InlineData("if (1n) console.log(1);")]
    [InlineData("function less(a: number | bigint, b: number | bigint): boolean { return a < b; } console.log(less(1n, 2));")]
    [InlineData("console.log((1n).toLocaleString());")]
    [InlineData("console.log(new WeakMap<bigint, string>().get(1n));")]
    public async Task RefusesUnsupportedOperations(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.DoesNotContain(compilation.Diagnostics.Items, diagnostic => diagnostic.Message.Contains("Internal compiler error", StringComparison.OrdinalIgnoreCase));
    }
}
