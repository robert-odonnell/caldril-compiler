namespace Caldril.TypeScript.Frontend.Tests;

// A mapped 'as' is represented by the checker's output members.
public sealed class MappedKeyRemappingTests
{
    [Fact]
    public async Task RenamesFiltersAndExpandsKeys()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Fields<T> = { -readonly [K in keyof T as K extends "skip" ? never :
                K extends string ? K | `get-${K}` : never]-?: T[K] };
            type View = Fields<{ readonly x?: number; skip: boolean; y: string }>;
            function change(v: View): string {
                v["get-x"] += 2;
                return v["get-y"] + v["get-x"];
            }
            const v: View = { x: 1, "get-x": 3, y: "a", "get-y": "b" };
            console.log(change(v));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("b5\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task GetterNamesUseTheClosedTypeArgument()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Getters<T> = { [K in keyof T as `get${Capitalize<string & K>}`]: () => T[K] };
            function label(g: Getters<{ id: number; name: string }>): string {
                return g.getName() + g.getId();
            }
            console.log(label({ getId: () => 4, getName: () => "row" }));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("row4\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CollisionsUseTheCombinedMemberType()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Joined = { [K in "a" | "b" as "value"]: K extends "a" ? number : string };
            const row: Joined = { value: 1 };
            console.log(row.value);
            row.value = "ok";
            console.log(row.value);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1\nok\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task OptionalMembersAndEmptyResultsKeepTheirSemantics()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Maybe = { readonly [K in "x" as "newX"]?: number };
            function read(v: Maybe): number { return v.newX ?? 7; }
            type Empty = { [K in "x" as never]: number };
            function echo(v: Empty): Empty { return v; }
            console.log(read({}));
            console.log(read({ newX: 0 }));
            console.log(echo(3) === 3);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7\n0\ntrue\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task NumericLiteralKeysSelectTheSameSlotAsTheirStringNames()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Positions = { [K in "first" | "last" as K extends "first" ? 1 | "1" : 2]: number };
            function increment(v: Positions, k: 1 | 2): void { v[k] += 1; }
            const v: Positions = { 1: 2, 2: 8 };
            increment(v, 2);
            console.log(v[1] + v["2"]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("11\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task InheritedReadonlySurvivesRenaming()
    {
        var compilation = await Toolchain.CompileAsync("""
            type Rename<T> = { [K in keyof T as "renamed"]: T[K] };
            function write(v: Rename<{ readonly x: number }>) { v.renamed = 3; }
            """);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Message.Contains("read-only") || d.Message.Contains("readonly"));
    }

    // CMP-HIL-006(11). These signatures do not read a value.
    [Theory]
    [InlineData("type M = { [K in 'a' as '\uFDD0call']: number }; function f(x: M) {}")]
    [InlineData("declare const token: unique symbol; type M = { [K in 'a' as typeof token]: number }; function f(x: M) {}")]
    public async Task RemappedKeysAreAllowedInTypePositions(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
    }

    [Fact]
    public async Task RemappingToABoundSymbolSelectsItsMember()
    {
        var run = await Toolchain.RunLevel4Async("""
            const token = Symbol('key');
            type M = { [K in 'a' as typeof token]: number };
            function f(x: M) { return x[token]; }
            console.log(f({ [token]: 1 }));
            """);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AMissingKeyOfARenamedDictionaryTrapsInGenericCode()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type G<T> = { [K in keyof T as `g-${string & K}`]: T[K] };
            class R<T> {
                constructor(readonly all: G<T>) {}
                read<K extends keyof G<T>>(k: K): G<T>[K] { return this.all[k]; }
            }
            console.log(new R<Record<string, number | undefined>>({}).read("g-b") === undefined);
            console.log(new R<Record<string, number>>({}).read("g-b") + 1);
            """, expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("true\n", run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Contains("expected Number", run.StandardError, StringComparison.Ordinal);
    }
}
