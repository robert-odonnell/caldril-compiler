namespace Caldril.TypeScript.Frontend.Tests;

public sealed class MembershipContextTests
{
    // A literal, a union of literal names and a runtime string all
    // test the entry itself, including an entry that holds undefined.
    [Fact]
    public async Task DictionaryKeysHaveTheSamePresenceAcrossExpressions()
    {
        var tests = new[] { "toString", "constructor", "valueOf", "hasOwnProperty", "__proto__" };
        var cases = tests.Select(name => $$"""
            {
                const d: Record<string, number | undefined> = {};
                function show(k: string, fixed: "{{name}}" | "other") {
                    console.log("{{name}}" in d, fixed in d, k in d, Object.hasOwn(d, k));
                }
                function put(k: string) { d[k] = undefined; }
                show("{{name}}", "{{name}}");
                put("{{name}}");
                show("{{name}}", "{{name}}");
            }
            """);
        var run = await Toolchain.RunLevel4Async(string.Join("\n", cases));
        // The inherited __proto__ setter ignores undefined. The other names acquire own properties.
        const string inherited = "true true true false\n";
        Assert.Equal(string.Concat(Enumerable.Repeat(inherited + "true true true true\n", 4)) + inherited + inherited, run.StandardOutput);
    }

    [Fact]
    public async Task DeletingADictionaryEntryIsExcludedFromLevelTwo()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "const d: Record<string, number | undefined> = {}; delete d['toString'];");
        Assert.Null(result.Image);
        Assert.Equal("Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task RecordsOrdinaryObjectsAndEnumsInheritNames()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const r: Record<string, number> = { a: 1 }; console.log("toString" in r);
            const o: { a: number, b?: number } = { a: 1 };
            enum E { a, b }
            function show(k: string) { console.log(k in o, Object.hasOwn(o, k), k in E, Object.hasOwn(E, k)); }
            show("a"); show("b"); o.b = 2; show("b"); show("toString"); show("missing");
            """);
        Assert.Equal("true\ntrue true true true\nfalse false true true\ntrue true true true\ntrue false true false\nfalse false false false\n", run.StandardOutput);
    }

    [Fact]
    public async Task KnownMemberTestsEvaluateThePrivateReceiverOnceInSourceOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box {
                private readonly names = { a: 1 };
                target(): Box { console.log("receiver"); return this; }
                key(): string { console.log("key"); return "a"; }
                test() {
                    console.log(this.key() in this.target().names);
                    console.log(Object.hasOwn(this.target().names, this.key()));
                }
            }
            new Box().test();
            """);
        Assert.Equal("key\nreceiver\ntrue\nreceiver\nkey\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task MembershipEvaluatesOperandsOnceInSourceOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let k = "a";
            const d: Record<string, number> = { a: 1 };
            function target() { console.log("receiver"); k = "b"; return d; }
            function key() { console.log("key"); return k; }
            console.log(k in target());
            k = "a"; console.log(key() in target());
            k = "a"; console.log(Object.hasOwn(target(), key()));
            """);
        Assert.Equal("receiver\ntrue\nkey\nreceiver\ntrue\nreceiver\nkey\nfalse\n", run.StandardOutput);
    }
}
