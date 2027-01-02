using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class WellKnownIteratorTests
{
    // The method runs with its receiver. A break closes
    // the current iterator; spread and destructuring acquire fresh ones.
    [Fact]
    public async Task GeneratorMethodSuppliesTheProtocol()
    {
        await Output("""
            class Numbers {
                start = 4;
                *[Symbol.iterator]() {
                    try { yield this.start; yield this.start + 1; }
                    finally { console.log("closed"); }
                }
            }
            const source = new Numbers();
            for (const n of source) { console.log(n); break; }
            console.log([...source].join(","));
            const [first] = source;
            console.log(first);
            console.log(source[Symbol.iterator]().next().value);
            const literal = { *[Symbol.iterator]() { yield 6; } };
            console.log([...literal].join(","));
            """, "4\nclosed\nclosed\n4,5\nclosed\n4\n4\n6\n", TestLevel.Level3);
    }

    // The string and symbol coexist in one view.
    [Fact]
    public async Task ObjectMethodsKeepDistinctKeysAndCloseOnBreak()
    {
        await Output("""
            class Cursor {
                n = 0;
                next() { this.n++; return { done: this.n > 2, value: this.n }; }
                return() { console.log("return"); return { done: true, value: 0 }; }
            }
            const source = {
                "<Symbol.iterator>"() { return 99; },
                [Symbol.iterator]() { console.log("open"); return new Cursor(); }
            };
            console.log(source["<Symbol.iterator>"]());
            for (const n of source) { console.log(n); break; }
            console.log([...source].join(","));
            """, "99\nopen\n1\nreturn\nopen\n1,2\n");
    }

    // A narrower cursor type can hide the actual return method.
    [Fact]
    public async Task ClosingANarrowedCursorUsesTheActualObject()
    {
        await Output("""
            interface Step { done: boolean; value: number }
            interface Narrow { next(): Step }
            class Cursor {
                next(): Step { return { done: false, value: 7 }; }
                return(): Step { console.log("closed"); return { done: true, value: 0 }; }
            }
            class Values { [Symbol.iterator](): Narrow { return new Cursor(); } }
            function first(): number { for (const n of new Values()) return n; return 0; }
            console.log(first());
            """, "closed\n7\n");
    }

    // next() returns the profile library's discriminated
    // union. An exhausted iterator is never advanced again by a rest pattern.
    [Fact]
    public async Task AnnotatedIteratorResultsPreserveOmittedDoneAndExhaustion()
    {
        await Output("""
            class Cursor {
                n = 0;
                next(): IteratorResult<number> {
                    this.n++;
                    console.log("next", this.n);
                    if (this.n < 2) return { value: 3 };
                    return { done: true, value: 99 };
                }
            }
            class Source { [Symbol.iterator]() { return new Cursor(); } }
            const [a, b = 5, ...rest] = new Source();
            console.log(a, b, rest.length);
            """, "next 1\nnext 2\n3 5 0\n", TestLevel.Level3);
    }

    // A Map consumes each pair before advancing.
    [Fact]
    public async Task CollectionsAndDelegationConsumeEachStepInOrder()
    {
        await Output("""
            class Numbers {
                *[Symbol.iterator]() { yield 4; yield 4; yield 8; return 17; }
            }
            class Pairs {
                *[Symbol.iterator](): Generator<[number, number], void, unknown> {
                    const p: [number, number] = [1, 4];
                    yield p;
                    p[0] = 2;
                    p[1] = 8;
                    yield p;
                }
            }
            function* delegate() { const result = yield* new Numbers(); console.log(result); }
            const set = new Set<number>(new Numbers());
            const map = new Map<number, number>(new Pairs());
            console.log(set.size, map.get(1), map.get(2));
            console.log([...delegate()].join(","));
            """, "2 4 8\n17\n4,4,8\n");
    }

    // A body throw wins over a failing close, while a break observes
    // the close exception. Neither next() nor a done/value getter fault closes.
    [Fact]
    public async Task ClosingPreservesThePendingException()
    {
        await Output("""
            class Cursor {
                next() { return { done: false, value: 1 }; }
                return() { console.log("close"); if (1 < 2) throw new Error("cleanup"); return { done: true, value: 0 }; }
            }
            const source = { [Symbol.iterator]() { return new Cursor(); } };
            try { for (const n of source) { throw new Error("body"); } }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            try { for (const n of source) break; }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "close\nbody\nclose\ncleanup\n");
    }

    // A missing delegate.throw calls return, then raises TypeError.
    [Fact]
    public async Task YieldStarClosesADelegateWithoutThrow()
    {
        await Output("""
            interface Step { done: boolean; value: number }
            class Cursor {
                next(): Step { return { done: false, value: 7 }; }
                return(): Step { console.log("closed"); return { done: true, value: 31 }; }
            }
            class Range { [Symbol.iterator]() { return new Cursor(); } }
            function* run(): Generator<number, number, unknown> {
                const result = yield* new Range();
                return typeof result === "number" ? result : 0;
            }
            const a = run();
            console.log(a.next().value, a.return(12).value);
            const b = run();
            console.log(b.next().value);
            try { b.throw(new Error("x")); } catch (e) { console.log(e instanceof TypeError); }
            """, "closed\n7 31\n7\nclosed\ntrue\n");
    }

    // A delegate sees the sent input and may keep yielding after return.
    [Fact]
    public async Task DelegationForwardsNextThrowAndReturnArguments()
    {
        await Output("""
            interface Step { done: boolean; value: number }
            class Cursor {
                next(n?: number): Step { return { done: false, value: n ?? 1 }; }
                return(n?: number): Step { return { done: false, value: n ?? 0 }; }
                throw(e: unknown): Step { return { done: true, value: e instanceof Error ? 42 : 0 }; }
            }
            class Source { [Symbol.iterator]() { return new Cursor(); } }
            function* run(): Generator<number, number, number> {
                const result = yield* new Source();
                return typeof result === "number" ? result : 0;
            }
            const g = run();
            console.log(g.next().value);
            console.log(g.next(9).value);
            console.log(g.return(17).value);
            console.log(g.throw(new Error("x")).value);
            """, "1\n9\n17\n42\n");
    }

    // RMOD-IDENTITY-005(1), VM-LOAD-016(1). The loader checks the tag across
    // the boundary even when both names have exactly the same UTF-8 spelling.
    [Fact]
    public async Task ImportedHooksKeepTheirShapeAndDescriptorKeys()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "IteratorLibrary", [], ("api.ts", """
            export interface Step { done: boolean; value: number }
            export interface Cursor { next(): Step; return(): Step; }
            export interface Source { [Symbol.iterator](): Cursor; iterator(): Cursor; }
            export class Numbers {
                [Symbol.iterator](): Cursor {
                    let n = 0;
                    return { next(): Step { n++; return { done: n > 2, value: n }; },
                        return(): Step { console.log("closed"); return { done: true, value: 0 }; } };
                }
            }
            export function source(): Source {
                return { [Symbol.iterator](): Cursor { return new Numbers()[Symbol.iterator](); },
                    iterator(): Cursor { return new Numbers()[Symbol.iterator](); } };
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Numbers, source } from "IteratorLibrary/api.ts";
            for (const n of new Numbers()) { console.log(n); break; }
            console.log([...source()].join(","));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\nclosed\n1,2\n", run.StandardOutput);
    }

    // RMOD-IDENTITY-005(1), VM-LOAD-016(1). No declaration token is involved.
    [Theory]
    [InlineData("iterator")]
    [InlineData("<Symbol.iterator>")]
    public async Task ManagedLinkerRejectsStringSubstitution(string spelling)
    {
        var provider = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Protocol", [], ("api.ts", """
            export interface Cursor { next(): { done: boolean; value: number } }
            export function source(): { [Symbol.iterator](): Cursor } {
                return { [Symbol.iterator](): Cursor { return { next() { return { done: true, value: 1 }; } }; } };
            }
            """));
        var importer = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "consumer", "main.ts", [provider.Module], ("main.ts", """
            import { source } from "Protocol/api.ts";
            for (const n of source()) console.log(n);
            """));
        Assert.True(importer.Succeeded, TypeScriptProjects.Describe(importer));
        Assert.Empty(importer.Image!.References);
        var wrong = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "consumer", "main.ts", [provider.Module],
            ("main.ts", $$"""
                import { source } from "Protocol/api.ts";
                const wrong: ReturnType<typeof source> = { "{{spelling}}": () => source()[Symbol.iterator]() };
                """));
        Assert.False(wrong.Succeeded);
        Assert.Contains(wrong.Diagnostics.Items, item => item.ExternalCode is "TS2353" or "TS2741" or "TS2322");
    }

    // A continue to the same loop keeps its cursor. A step failure leaves
    // the iterator without consulting return, including a failing value getter.
    [Fact]
    public async Task LabelledContinueAndStepFaultsDoNotClose()
    {
        await Output("""
            class Cursor {
                n = 0;
                next() { this.n++; return { done: this.n === 3, value: this.n }; }
                return() { console.log("closed"); return { done: true, value: 0 }; }
            }
            const source = { [Symbol.iterator]() { return new Cursor(); } };
            outer: for (const n of source) { console.log(n); if (n === 1) continue outer; break outer; }
            class BadStep { done = false; get value(): number { throw new Error("value"); } }
            const bad = { [Symbol.iterator]() { return {
                next() { return new BadStep(); },
                return() { console.log("unexpected"); return { done: true, value: 0 }; }
            }; } };
            try { for (const n of bad) console.log(n); }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "1\n2\nclosed\nvalue\n", TestLevel.Level2);
    }

    // A public library Iterable view keeps its iterator methods.
    [Fact]
    public async Task ExplicitIterableAndIteratorUseTheLibraryResult()
    {
        await Output("""
            class Cursor {
                n = 0;
                next(): IteratorResult<number> { this.n++; return this.n < 3 ? { value: this.n } : { done: true, value: 0 }; }
                return(): IteratorResult<number> { console.log("closed"); return { done: true, value: 0 }; }
            }
            class Source { [Symbol.iterator](): Iterator<number> { return new Cursor(); } }
            function first(s: Iterable<number>): void { for (const n of s) { console.log(n); break; } }
            first(new Source());
            """, "1\nclosed\n");
    }

    // Array.from uses the iterator before length, even through a narrower view.
    [Fact]
    public async Task LengthMapperChecksForAHiddenIterator()
    {
        const string function = """
            interface Sized { [i: number]: unknown; length: number }
            function map(x: Sized): number[] { return Array.from(x, (_, i) => i + 10); }
            """;
        const string source = function + """

            console.log(map({ length: 2 }).join(","));
            const x = { length: 2, *[Symbol.iterator]() { yield 5; } };
            console.log(map(x).join(","));
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, "10,11\n10\n"), (run.ExitCode, run.StandardOutput));
        // Level 4 does not hide a member that the operation could find.
        Assert.Null((await Toolchain.CompileAsync(source)).Image);
    }

    // spec: CMP-HIL-006(4)
    [Fact]
    public async Task LengthWithoutANumericIndexDoesNotSatisfyArrayLike()
    {
        const string source = """
            interface Sized { length: number }
            function map(x: Sized): number[] { return Array.from(x, (_, i) => i + 10); }
            """;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2769", error.ExternalCode);
        Assert.Equal(source.IndexOf("x,", StringComparison.Ordinal), error.Span.Start);
        Assert.Equal(1, error.Span.Length);
        Assert.Contains("Index signature for type 'number' is missing", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Symbol.iterator")]
    [InlineData("Symbol.asyncIterator")]
    [InlineData("Symbol.dispose")]
    [InlineData("Symbol.asyncDispose")]
    public async Task WellKnownSymbolsKeepTheirIdentity(string key) =>
        await Output($"const s = {key}; console.log(s === {key}, typeof s);", "true symbol\n");

    [Fact]
    public async Task AnIteratorCanReceiveANumber() =>
        await Output("""
            function send(i: Iterator<number, number, number>) { console.log(i.next(3).value); }
            function* g(): Generator<number, number, number> { return yield 2; }
            const i = g(); i.next(); send(i);
            """, "3\n");

    [Fact]
    public async Task AStringCannotReplaceTheProtocolKey()
    {
        var result = await Toolchain.CompileAsync("for (const x of { '<Symbol.iterator>'() { return 1; } }) {}");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Symbol.iterator", StringComparison.Ordinal));
    }

    private static async Task Output(string source, string expected, TestLevel level = TestLevel.Level4, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await Toolchain.RunAtLevelAsync(level switch
        {
            TestLevel.Level2 => Toolchain.Level2.Value,
            TestLevel.Level3 => Toolchain.Level3.Value,
            _ => Toolchain.Level4.Value,
        }, source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
