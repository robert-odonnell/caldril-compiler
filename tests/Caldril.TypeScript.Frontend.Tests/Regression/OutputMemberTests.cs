namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class OutputMemberTests
{
    [Fact]
    public async Task OutputUsesInsertionOrderAndDistinguishesAbsentFromUndefined()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Row { a: number; b: string; c: boolean }
            const row: Row = { c: true, b: "test", a: 2.5 };
            const held: unknown = row;
            console.log(held, JSON.stringify(held));
            interface Outer { row: Row; missing?: number; present?: number | undefined }
            const outer: Outer = { row, present: undefined };
            console.log(outer as unknown, JSON.stringify(outer));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("""
            { c: true, b: "test", a: 2.5 } {"c":true,"b":"test","a":2.5}
            { row: { c: true, b: "test", a: 2.5 }, present: undefined } {"row":{"c":true,"b":"test","a":2.5}}
            """.ReplaceLineEndings("\n"), run.StandardOutput.TrimEnd());
    }

    // Later consumers use the provider's
    // public keys. A user method still has access to its private storage.
    [Fact]
    public async Task ProviderKeepsPrivateFieldsOutOfBothWalks()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("data.ts", """
            class Row { private hidden = 7; x = 1; read() { return this.hidden; } }
            export function make(): unknown { return new Row(); }
            export function wrap<T>(item: T): unknown { return { item }; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { make, wrap } from "Lib/data.ts";
            const row = make();
            console.log(row, JSON.stringify(row));
            console.log(wrap(row), JSON.stringify(wrap(row)));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("""
            Row { x: 1 } {"x":1}
            { item: Row { x: 1 } } {"item":{"x":1}}
            """.ReplaceLineEndings("\n"), run.StandardOutput.TrimEnd());
    }

    // Printing one field can change a later field.
    [Fact]
    public async Task ReadsAfterEachConversion()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class First { toString(): string { row.last = 2; return "first"; } }
            const row = { first: new First(), last: 1 };
            console.log(row as unknown);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("{ first: first, last: 2 }", run.StandardOutput.TrimEnd());
    }

    // Non-public storage need not itself be JSON data.
    [Fact]
    public async Task TypedAndErasedClassesListOnlyPublicFields()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Base {
                start = 1;
                private hidden = new Date(0);
                protected other = 3;
                #own = 4;
                end = 5;
                read() { return this.hidden.getTime() + this.#own; }
            }
            class Derived extends Base { private secret = 6; last = 7; value() { return this.secret; } }
            class Custom { private secret = 8; toJSON() { return this.secret; } }
            const row = new Derived();
            const view: { start: number } = row;
            console.log(row, JSON.stringify(row), JSON.stringify(view), JSON.stringify(row as unknown));
            console.log(JSON.stringify(new Custom()));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("""
            Derived { start: 1, end: 5, last: 7 } {"start":1,"end":5,"last":7} {"start":1,"end":5,"last":7} {"start":1,"end":5,"last":7}
            8
            """.ReplaceLineEndings("\n"), run.StandardOutput.TrimEnd());
    }

    // Both walks snapshot the keys, then read each value as they reach it.
    // A conversion can change the next value, but a new key waits for the next walk.
    [Fact]
    public async Task ConversionsCanAddALaterOptionalKey()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class First {
                toString(): string { row.last = undefined; row.added = 4; return "changed"; }
                toJSON(): string { data.last = undefined; data.added = 4; return "changed"; }
            }
            interface RecordView { first: First; last?: number; added?: number }
            const row: RecordView = { first: new First(), last: 2 };
            const data: RecordView = { first: new First(), last: 2 };
            console.log(row as unknown);
            console.log(row as unknown);
            console.log(JSON.stringify(data as unknown));
            console.log(JSON.stringify(data as unknown));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("""
            { first: changed, last: undefined }
            { first: changed, last: undefined, added: 4 }
            {"first":"changed"}
            {"first":"changed","added":4}
            """.ReplaceLineEndings("\n"), run.StandardOutput.TrimEnd());
    }
}
