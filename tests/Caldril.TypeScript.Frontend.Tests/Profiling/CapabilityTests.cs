using System.Text.RegularExpressions;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests.Profiling;

public sealed partial class CapabilityTests
{
    private const string Classes = """
        class Dog { bark = 1; [Symbol.dispose](): void {} speak(times: number): number { return times; } }
        class Cat { meow = 1; [Symbol.dispose](): void {} speak(times: number, loud?: boolean): number { return times; } }
        class Box<T> { constructor(readonly value: T) {} speak(times: number): number { return times; } }
        const pet = (): Dog | Cat => new Dog();

        """;

    // Each program uses every case of its dispatch, or every member the library declares.
    private static readonly Dictionary<string, string> Built = new()
    {
        ["AssignmentTarget"] = """
            class Point { x = 0; set y(value: number) { this.x = value; } get y(): number { return this.x; } }
            const point = new Point(), list = [1, 2], table: Record<string, number> = {};
            let one = 0, rest: number[] = [];
            [one, point.x, point.y] = [1, 2, 3];
            [list[0], table["a"], table.b] = [5, 6, 7];
            [one = 8, ...rest] = list;
            ({ x: one, x: list[1] } = point);
            [[one], { x: point.x }] = [[1], { x: 2 }];
            list.length = 1;
            console.log(one, rest.length, point!.x);
            """,
        ["BinaryOperator"] = """
            let n = 7, s = "a", b = 5n, flag = false as boolean, absent: number | undefined;
            console.log(n + 1, n - 1, n * 2, n / 2, n % 2, n ** 2, n << 1, n >> 1, n >>> 1, n & 1, n | 1, n ^ 1, s + 1);
            console.log(b + 1n, b - 1n, b * 2n, b / 2n, b % 2n, b ** 2n, b << 1n, b >> 1n, b & 1n, b | 1n, b ^ 1n);
            console.log(n < 1, n > 1, n <= 1, n >= 1, n === 1, n !== 1, s < "b", b < 1n, "x" in { x: 1 });
            console.log(flag && n, flag || n, absent ?? n);
            n += 1; n -= 1; n *= 2; n /= 2; n %= 5; n **= 2; n <<= 1; n >>= 1; n >>>= 1; n &= 3; n |= 1; n ^= 1; s += "b";
            flag &&= true; flag ||= true; absent ??= 1;
            """,
        ["DestructuringElement"] = """
            const [a, , [b] = [1], ...rest] = [1, 2, [3], [4]] as const;
            const { x, y: { z }, w = 5, ...others } = { x: 1, y: { z: 2 }, u: 3 } as { x: number; y: { z: number }; w?: number; u: number };
            console.log(a, b, rest.length, x, z, w, others.u);
            """,
        ["Expression"] = """
            class Animal { name = "a"; self(): this { return this; } }
            class Hen extends Animal { override self(): this { return super.self(); } }
            const made = new Hen(), text = `<${made.name}>`, pattern = /a/g, big = 1n, nothing = null;
            const twice = (value: number) => value * 2, named = function (value: number) { return value; };
            const kind = class { v = 1; };
            let count = 0;
            console.log(twice(1), named(2), new kind().v, text, big, nothing === null, pattern.flags, typeof count);
            console.log((count++, --count), !(count > 1), count > 1 ? 1 : 2, [1, ...[2]].length, { a: 1 }.a, made!.name, made?.name, made["name"]);
            console.log((made as Animal).name, (made satisfies Animal).name, void 0 === undefined, String.raw`a\n`);
            async function wait(): Promise<number> { return await Promise.resolve(1); }
            function* numbers(): Generator<number> { yield 1; yield* [2]; }
            for (const value of numbers()) console.log(value);
            console.log(await wait());
            """,
        ["GeneratorResultMember"] = """
            function* numbers(): Generator<number, string> { yield 1; return "end"; }
            const step = numbers().next();
            console.log(step.done, step.value);
            """,
        ["NumberConversion"] = """
            function convert(value: string | number | boolean, big: bigint, text: string | number): number { return Number(value) + Number(big) + Number(text); }
            console.log(convert("1", 2n, 3), Number("4"), Number(true));
            """,
        ["ObjectLiteralProperty"] = """
            const x = 1, more = { b: 2 };
            const made = { x, y: 2, "quoted name": 3, ["computed"]: 6, method(): number { return this.y; } }, spread = { ...more, c: 3 };
            console.log(made.x, made.y, made["quoted name"], made.computed, made.method(), spread.b);
            """,
        ["OptionalChainLink"] = """
            class Node2 { next?: Node2; value = 1; make?: (n: number) => number; get(): number { return 1; } get size(): number { return 2; } }
            function read(node: Node2 | undefined, list: number[] | undefined, text: string | undefined, table: Record<string, number> | undefined): void {
                console.log(node?.next?.value, node?.get(), node?.size, node?.make?.(1), node?.next!.value);
                console.log(list?.[0], list?.length, list?.map(x => x).length, text?.length, text?.trim().length, text?.[0], table?.["a"], table?.b);
            }
            read(new Node2(), [1], "a", {});
            """,
        ["PrefixOperator"] = """
            let n = 1, b = 2n;
            console.log(+n, -n, ~n, !(n > 1), ++n, --n, -b, ~b);
            """,
        ["Statement"] = """
            let old = 1, block = 2; const fixed = 3;
            ;
            { using held = { [Symbol.dispose](): void {} }; }
            enum Size { Small, Large }
            type Named = { name: string };
            interface Shape { size: Size }
            namespace Tools { export const one = 1; }
            outer: for (let i = 0; i < 3; i++) { for (const x of [1, 2]) { if (x === 1) continue outer; else break outer; } }
            while (block > 0) { block--; }
            do { block++; } while (block < 2);
            for (const key of ["a"]) console.log(key);
            switch (fixed as number) { case 3: old++; break; default: old--; }
            try { throw new Error("a"); } catch (error) { console.log("caught"); } finally { old = 5; }
            function late(): number { return Size.Large; }
            named: { if (old === 5) break named; }
            console.log(old, late(), Tools.one);
            """,
        ["StaticMember"] = """
            class Counter {
                static count = 1; static readonly limit = 2; static #hidden = 3;
                static get hidden(): number { return Counter.#hidden; }
                static set hidden(value: number) { Counter.#hidden = value; }
                static { Counter.count = 4; }
                static next(): number { return ++Counter.count; }
                static async later(): Promise<number> { return 1; }
                static *all(): Generator<number> { yield 1; }
            }
            Counter.hidden = 5;
            console.log(Counter.next(), Counter.limit, Counter.hidden, await Counter.later(), [...Counter.all()].length);
            """,
        ["ArrayMember"] = """
            const list = [3, 1, 2], deep = [[1], [2]];
            console.log(list.length, list.at(0), list.push(4), list.pop(), list.shift(), list.unshift(3), list.reverse().length, list.copyWithin(0, 1).length);
            console.log(list.splice(0, 1).length, list.fill(1).length, list.toReversed().length, list.toSorted((a, b) => a - b).length, list.toSpliced(0, 1).length, list.with(0, 9).length);
            console.log(list.slice(0).length, list.concat([1]).length, list.includes(1), list.indexOf(1), list.lastIndexOf(1), list.join("-"));
            list.forEach(x => { console.log(x); });
            console.log(list.map(x => x + 1).length, list.filter(x => x > 1).length, list.some(x => x > 1), list.every(x => x > 1));
            console.log(list.findIndex(x => x > 1), list.findLastIndex(x => x > 1), list.find(x => x > 1), list.findLast(x => x > 1));
            console.log(deep.flat().length, list.flatMap(x => [x, x]).length, list.reduce((a, b) => a + b, 0), list.reduceRight((a, b) => a + b, 0), list.sort((a, b) => a - b).length);
            for (const [at, x] of list.entries()) console.log(at, x);
            for (const at of list.keys()) console.log(at);
            for (const x of list.values()) console.log(x);
            console.log(Array.of(1, 2).length, Array.from([1], x => x + 1).length, Array.isArray(list));
            """,
        ["BigIntMember"] = """
            const big = 12n;
            console.log(big.toString(), BigInt.asIntN(8, big), BigInt.asUintN(8, big));
            """,
        ["BufferViewMember"] = """
            const buffer = new ArrayBuffer(16), view = new DataView(buffer), bytes = Uint8Array.from([1, 2]);
            console.log(buffer.byteLength, buffer.slice(0, 4).byteLength, view.byteLength, view.byteOffset, view.buffer.byteLength);
            console.log(bytes.BYTES_PER_ELEMENT, bytes.length, bytes.byteLength, bytes.byteOffset, bytes.buffer.byteLength, Float64Array.of(1).length);
            view.setInt8(0, 1); view.setUint8(0, 1); view.setInt16(0, 1); view.setUint16(0, 1); view.setInt32(0, 1); view.setUint32(0, 1);
            view.setFloat32(0, 1); view.setFloat64(0, 1); view.setBigInt64(0, 1n); view.setBigUint64(0, 1n);
            console.log(view.getInt8(0), view.getUint8(0), view.getInt16(0), view.getUint16(0), view.getInt32(0), view.getUint32(0));
            console.log(view.getFloat32(0), view.getFloat64(0), view.getBigInt64(0), view.getBigUint64(0));
            """,
        ["CollectionMember"] = """
            class Key { v = 1; }
            const map = new Map<string, number>([["a", 1]]), set = new Set([1, 2]), other = new Set([2]), key = new Key();
            console.log(Map.groupBy([1, 2], value => value % 2).size);
            const weakMap = new WeakMap<Key, number>(), weakSet = new WeakSet<Key>();
            console.log(map.size, map.get("a"), map.has("a"), map.getOrInsert("b", 2), map.getOrInsertComputed("c", k => k.length), map.set("d", 4).size, map.delete("d"));
            map.forEach((value, k) => { console.log(k, value); });
            for (const [k, v] of map.entries()) console.log(k, v);
            for (const k of map.keys()) console.log(k);
            for (const v of map.values()) console.log(v);
            console.log(set.size, set.has(1), set.add(3).size, set.delete(3), set.union(other).size, set.intersection(other).size, set.difference(other).size);
            console.log(set.symmetricDifference(other).size, set.isSubsetOf(other), set.isSupersetOf(other), set.isDisjointFrom(other));
            set.forEach(value => { console.log(value); });
            for (const [k] of set.entries()) console.log(k);
            console.log([...set.keys(), ...set.values()].length);
            weakMap.set(key, 1); weakSet.add(key);
            console.log(weakMap.get(key), weakMap.has(key), weakMap.getOrInsert(key, 2), weakMap.getOrInsertComputed(key, () => 3), weakMap.delete(key), weakSet.has(key), weakSet.delete(key));
            map.clear(); set.clear();
            """,
        ["ConsoleMember"] = """
            console.log("a", 1); console.error("b");
            """,
        ["DateMember"] = """
            const date = new Date(0);
            console.log(date.valueOf(), date.getTime(), date.toISOString(), date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate(), date.getUTCDay());
            console.log(date.getUTCHours(), date.getUTCMinutes(), date.getUTCSeconds(), date.getUTCMilliseconds(), Date.parse("2020-01-01T00:00:00Z"), Date.UTC(2020, 1));
            """,
        ["MathMember"] = """
            console.log(Math.E, Math.LN10, Math.LN2, Math.LOG2E, Math.LOG10E, Math.PI, Math.SQRT1_2, Math.SQRT2);
            console.log(Math.abs(1), Math.acos(1), Math.acosh(1), Math.asin(1), Math.asinh(1), Math.atan(1), Math.atanh(0), Math.atan2(1, 1), Math.cbrt(1), Math.ceil(1), Math.cos(1), Math.cosh(1));
            console.log(Math.exp(1), Math.expm1(1), Math.floor(1), Math.clz32(1), Math.imul(1, 1), Math.fround(1), Math.f16round(1), Math.hypot(1, 1), Math.sumPrecise([1]), Math.log(1), Math.log1p(1), Math.log10(1), Math.log2(1));
            console.log(Math.max(1, 2), Math.min(1, 2), Math.pow(1, 1), Math.round(1), Math.sign(1), Math.sin(1), Math.sinh(1), Math.sqrt(1), Math.tan(1), Math.tanh(1), Math.trunc(1));
            """,
        ["NumberMember"] = """
            const n = 1.5;
            console.log(n.toString(), n.toFixed(1), n.toExponential(1), n.toPrecision(2));
            console.log(Number.EPSILON, Number.MAX_SAFE_INTEGER, Number.MIN_SAFE_INTEGER, Number.MAX_VALUE, Number.MIN_VALUE, Number.NaN, Number.NEGATIVE_INFINITY, Number.POSITIVE_INFINITY);
            console.log(Number.isFinite(n), Number.isInteger(n), Number.isNaN(n), Number.isSafeInteger(n), Number.parseFloat("1"), Number.parseInt("1"));
            """,
        ["ObjectMember"] = """
            const table: Record<string, number> = { a: 1 };
            const pairs: [string, number][] = [["a", 1]];
            const made: Record<string, number> = Object.fromEntries(pairs);
            console.log(Object.groupBy([1, 2], value => String(value))["1"]?.length);
            console.log(Object.entries(table).length, Object.keys(table).length, Object.values(table).length, Object.hasOwn(table, "a"), Object.is(1, 1), made["a"]);
            """,
        ["RegexMember"] = """
            const pattern = /(a)(?<b>b)?/, match = pattern.exec("ab");
            console.log(pattern.source, pattern.flags, pattern.global, pattern.ignoreCase, pattern.multiline, pattern.dotAll, pattern.unicode, pattern.sticky, pattern.lastIndex, pattern.hasIndices, pattern.test("a"), pattern.toString());
            if (match) console.log(match.index, match.input, match[0], match.groups?.b);
            """,
        ["StringMember"] = """
            const s = "abcabc";
            console.log(s.toString(), s.length, s.charAt(0), s.codePointAt(0), s.at(0), s.slice(1), s.substring(1), s.indexOf("b"), s.lastIndexOf("b"), s.includes("b"));
            console.log(s.startsWith("a"), s.endsWith("a"), s.padStart(8), s.padEnd(8), s.repeat(2), s.trim(), s.trimStart(), s.trimEnd(), s.toUpperCase(), s.toLowerCase(), s.localeCompare("b"));
            console.log(s.replace("a", "b"), s.replaceAll("a", "b"), s.split("b").length, s.match(/a/)?.index, s.search(/a/), s.concat("d"));
            for (const found of s.matchAll(/a/g)) console.log(found.index);
            console.log(String.raw`a${1}`, String.fromCodePoint(65));
            """,
        ["TypedArrayMember"] = """
            const bytes = new Uint8Array([3, 1, 2]);
            console.log(bytes.at(0), bytes.subarray(1).length, bytes.slice(1).length, bytes.fill(1, 2).length, bytes.copyWithin(0, 1).length, bytes.reverse().length, bytes.toReversed().length);
            bytes.set([1, 2]);
            console.log(bytes.sort().length, bytes.toSorted().length, bytes.with(0, 1).length, bytes.includes(1), bytes.indexOf(1), bytes.lastIndexOf(1), bytes.join());
            bytes.forEach(x => { console.log(x); });
            console.log(bytes.map(x => x).length, bytes.filter(x => x > 1).length, bytes.some(x => x > 1), bytes.every(x => x > 1), bytes.findIndex(x => x > 1), bytes.findLastIndex(x => x > 1));
            console.log(bytes.find(x => x > 1), bytes.findLast(x => x > 1), bytes.reduce((a, b) => a + b, 0), bytes.reduceRight((a, b) => a + b, 0));
            for (const at of bytes.keys()) console.log(at);
            for (const x of bytes.values()) console.log(x);
            for (const [at, x] of bytes.entries()) console.log(at, x);
            """,
    };

    // What the library declares and a rule of its own refuses.
    private static readonly string[] RefusedMembers = ["toLocaleString", "random", "resizable", "maxByteLength", "resize", "transfer", "transferToFixedLength"];

    private static readonly Dictionary<string, string[]> Declarers = new()
    {
        ["ArrayMember"] = ["Array", "ReadonlyArray", "ArrayConstructor"],
        ["BigIntMember"] = ["BigInt", "BigIntConstructor"],
        ["BufferViewMember"] = ["ArrayBuffer", "DataView"],
        ["CollectionMember"] = ["Map", "MapConstructor", "ReadonlyMap", "Set", "ReadonlySet", "WeakMap", "WeakSet"],
        ["ConsoleMember"] = ["Console"],
        ["DateMember"] = ["Date"],
        ["MathMember"] = ["Math"],
        ["NumberMember"] = ["Number", "NumberConstructor"],
        ["ObjectMember"] = ["ObjectConstructor"],
        ["RegexMember"] = ["RegExp", "RegExpMatchArray"],
        ["StringMember"] = ["String", "StringConstructor", "TemplateStringsArray"],
        ["TypedArrayMember"] = ["ProfileTypedArray", "Uint8Array"],
    };

    public static TheoryData<string> BuiltNames() => [.. Built.Keys.Select(static capability => capability.ToString())];

    [Theory]
    [MemberData(nameof(BuiltNames))]
    public async Task ABuiltFormCompiles(string name)
    {
        var capability = name;
        var level = capability switch
        {
            "Statement" => Toolchain.Level2.Value, // labelled loop
            "AssignmentTarget" or "DestructuringElement" or "ObjectMember" or
                "OptionalChainLink" or "RegexMember" => Toolchain.Level3.Value,
            _ => Toolchain.Level4.Value,
        };
        var compilation = await Toolchain.CompileAtLevelAsync(level, Built[capability]);
        AssertAccepted(compilation);
    }

    // What looks like one of those forms and is built.
    [Theory]
    [InlineData("class A { m(): number { return 1; } f?: () => number; }\nconst a = new A(), s = [1];\nconsole.log(a.m?.(), a.f?.(), (s.push)?.(2));")]
    [InlineData("class R { [Symbol.dispose](): void {} close(): void { this[Symbol.dispose](); using it = this; } }\nclass P extends R {}\nclass Q extends R {}\nconst some = (): P | Q => new P();\n{ using held = some(); }\nnew R().close();")]
    [InlineData("class P { m(a: \"x\" | \"y\", b?: number): number { return 1; } }\nclass Q { m(a: string, b?: number): number { return 2; } }\nconst some = (): P | Q => new P();\nconsole.log(some().m(\"x\"));")]
    [InlineData("class Z { m(a: number): number { return 1; } }\nclass P extends Z { override m(a: number, b?: string): number { return 2; } }\nclass Q extends Z {}\nconst some = (): P | Q => new P();\nconsole.log(some().m(1));")]
    [InlineData("const some = (flag: boolean) => ({ ...(flag && { a: 1 }), b: 2 });\nconsole.log(some(true).b);")]
    [InlineData("function read<K extends string>(table: Record<string, number>, key: K): number | undefined { table[key] = 2; const at = table[key]; return at; }\nconsole.log(read({ a: 1 }, \"a\"));")]
    public async Task ANeighbourOfAFormThatIsNotBuiltCompiles(string program)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, program);
        AssertAccepted(compilation);
    }

    [Fact]
    public async Task AGenericKeyDoesNotPermitDelete()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "function remove<K extends string>(table: Record<string, number>, key: K) { delete table[key]; }");
        Assert.Null(result.Image);
        Assert.Contains("Deleting a property with `delete` is not in Caldril at level 2.", Assert.Single(result.Diagnostics.Items).Message);
    }

    // Each of these ended in an internal error, or had a branch of lowering that refused it.
    [Theory]
    [InlineData("function f<T extends number[]>(at: () => T): void { at().length = 1; }\nconst list = [1, 2, 3];\nf(() => list);\nconsole.log(list.length);", "1")]
    [InlineData("let calls = 0;\nconst list = [1, 2, 3], at = () => { calls++; return list; };\nif (at().length > 0) at().length--;\nconsole.log(list.length, calls);", "2 2")]
    [InlineData("function f<T extends Error[]>(errors: T): number { return new AggregateError(errors).errors.length; }\nconsole.log(f([new Error(\"a\")]));", "1")]
    [InlineData("function f<T extends number | undefined>(count: T): number { const list = [1, 2, 3]; list.splice(0, count); return list.length; }\nconsole.log(f(1), f(2));", "2 1")]
    [InlineData("function f<T extends string>(text: T | undefined): string | undefined { return text?.[0]; }\nfunction g<T extends number[]>(list: T | undefined): number | undefined { return list?.[1]; }\nconsole.log(f(\"abc\"), g([4, 5]), g(undefined));", "a 5 undefined")]
    [InlineData("const [a, ...[b, ...c]] = [1, 2, 3, 4], [d, ...[[e], g = 6]] = [1, [5]];\nconsole.log(a, b, c.join(), d, e, g);", "1 2 3,4 1 5 6")]
    [InlineData("function f<T extends Iterable<number>>(items: T): string { const hook = items[Symbol.iterator]; return typeof hook; }\nconsole.log(f([1]));\nfunction* g(): Generator<number> { yield 1; }\nfor (const x of g()[Symbol.iterator]()) console.log(x);", "function\n1")]
    public async Task AFormWhoseBranchIsGoneRuns(string program, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, program);
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AKeyThatMayBeANumberIsRefused()
    {
        var diagnostics = await CompileDiagnostics.CheckAsync("const key = (): string | number => 1, table: Record<string, number> = {};\nconsole.log(table[key()]);");
        Assert.Contains(diagnostics.Items, item => item.IsError && item.Message.Contains("key", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EveryMemberOfTheLibraryIsUsed()
    {
        var missing = new List<string>();
        foreach (var (capability, declarers) in Declarers)
            foreach (var declarer in declarers)
            {
                var symbol = ProfileLibrary.Instance.File.Locals()!.Get(declarer)!;
                var names = new[] { symbol.Members, symbol.Exports }.OfType<SymbolTable>().SelectMany(static table => table.All())
                    .Where(static member => (member.Value.Flags & SymbolFlags.TypeParameter) == 0).Select(static member => member.Key)
                    .Where(static name => char.IsAsciiLetter(name[0]) && name != "prototype").ToList();
                Assert.NotEmpty(names);
                missing.AddRange(names.Where(name => !RefusedMembers.Contains(name) && !Regex.IsMatch(Built[capability] +
                    (capability switch
                    {
                        "TypedArrayMember" => Built["BufferViewMember"],
                        // CMP-HIL-022. Byte operations are available only while building the runtime.
                        "StringMember" => StringMethodTests.ByteMethods,
                        _ => "",
                    }), $@"\.{name}\b")).Select(name => $"{declarer}.{name}"));
            }
        Assert.Equal("", string.Join(' ', missing));
    }

    // The inventory of lowering's default arms: a new `default:` or `_ =>` says what it stands for,
    // and one that refuses a form names the form's capability.
    private static void AssertAccepted(TypeScriptCompilation compilation) =>
        Assert.True(compilation.Succeeded, string.Join('\n', compilation.Diagnostics.Items.Select(static item => $"{item.Span.Start}: {item.Message}")));

    [GeneratedRegex(@"^(?: {4}| {8})(?:(?:private|internal|public|protected|static|override|sealed|readonly|async|new|abstract|virtual) )+.*?\b(\w+)(?:<[^>(]*>)?\(")]
    private static partial Regex Member();
}
