using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(22,47,49)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesLiteralWritesFitTheReturn(int level)
    {
        const string source = """
            interface O { k: 1 | 2; x?: number }
            function f(): { k: 1 | 2 } {
                const o: O = { k: 1, x: 3 };
                o.k = 2;
                delete o.x;
                return o;
            }
            console.log(f().k, Object.keys(f()).join());
            """;
        await CheckRewrite(level, source, "2 k\n");
    }

    // spec: CMP-HIL-006(22,47)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesLiteralValuesAndEntries(int level)
    {
        const string source = """
            function f(key: "x" | "y") {
                const d: Record<string,"a"|"b"> = { x:"a", y:"b", z:"a" };
                d[key] = "b";
                const before = Object.values(d);
                delete d.y;
                console.log(before.join(), Object.values(d).join(), Object.entries(d).join());
            }
            f("x"); f("y");
            """;
        await CheckRewrite(level, source, "b,b,a b,a x,b,z,a\na,b,a a,a x,a,z,a\n");
    }

    // spec: CMP-HIL-006(22,47,49)
    [Fact]
    public async Task HilAlternativesLiteralComputedKeysAffectOnlyTheirColumns()
    {
        const string source = """
            function f(key: "j"|"x"): {k:1|2} {
                const d: {k:1|2, x?:number, j?:number} = {k:1,x:3};
                d[key] = 3;
                delete d.x;
                return d;
            }
            console.log(f("x").k, Object.keys(f("j")).join());
            """;
        await CheckRewrite(4, source, "1 k,j\n");
    }

    // spec: CMP-HIL-006(22,47,49)
    [Theory]
    [InlineData("o.k++;")]
    [InlineData("o.k += 1;")]
    [InlineData("const w: {k:number}=o; w.k=3;")]
    [InlineData("const w: {k:number}=o; w.k=n;")]
    [InlineData("const w: {k:number,x?:number}=o; w[key]=3;")]
    public void HilAlternativesLiteralReturnsCheckTheWrittenValue(string write)
    {
        var source = $$"""
            function f(key:"x"|"k", n:number):{k:1|2} {
                const o: {k:1|2,x?:number} = {k:2,x:1};
                {{write}}
                delete o.x;
                return o;
            }
            console.log(f("k",3).k);
            """;
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(22,47)
    [Theory]
    [InlineData("w.x = 'c';")]
    [InlineData("w[key] = 'c';")]
    [InlineData("w[key] = value;")]
    [InlineData("w.x = 'c'; if (key === 'x') delete d.x;")]
    public void HilAlternativesLiteralEnumerationsIncludeAllWriters(string write)
    {
        var source = $$"""
            function f(key:string, value:string) {
                const d: Record<string,"a"|"b"> = {x:"a", z:"b"};
                const w: Record<string,string> = d;
                {{write}}
                const result = Object.values(d);
                delete d.x;
                return result.join();
            }
            console.log(f("x","c"));
            """;
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(22,47)
    [Theory]
    [InlineData("Object.values(d)")]
    [InlineData("Object.entries(d)")]
    public void HilAlternativesLiteralEnumerationsCheckHiddenKeys(string expression)
    {
        var source = $$"""
            const x = {k:"a", hidden:"c"};
            const d = x as Record<string, "a" | "b">;
            delete d.k;
            console.log({{expression}}.join());
            """;
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-HIL-006(22,47)
    [Fact]
    public async Task HilAlternativesLiteralJoinedTypesStayBounded()
    {
        var writes = string.Concat(Enumerable.Range(0, 500).Select(i => $"d.text = 'v{i}';\n"));
        var source = $$"""
            function f(): {k:1|2, text:string} {
                const d:{k:1|2, text:string, remove?:number} = {k:1, text:"start", remove:3};
                {{writes}}
                d.k = 2;
                delete d.remove;
                return d;
            }
            const result = f();
            console.log(result.k, result.text);
            """;
        await CheckRewrite(4, source, "2 v499\n");
    }

    // spec: CMP-HIL-006(22,47,49)
    [Fact]
    public async Task HilAlternativesLiteralDictionaryUsesTheValueThroughTheOtherName()
    {
        const string source = """
            function f(key: string) {
                const d: Record<string, "a" | "b"> = { x: "a", z: "b" };
                const w: Record<string, string> = d;
                w[key] = "b";
                const before = Object.values(d);
                delete d.x;
                console.log(before.join(), Object.entries(d).join());
            }
            f("x"); f("y");
            """;
        await CheckRewrite(4, source, "b,b z,b\na,b,b z,b,y,b\n");
    }

    // spec: CMP-HIL-006(22,47,49)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesLiteralLargeFiniteWritesFitAFieldAndAnEnumeration(int level)
    {
        var names = Enumerable.Range(0, 32).Select(i => $"'v{i}'").ToArray();
        var fields = string.Join(",", names.Select((value, i) => $"k{i}:{value}"));
        var writes = string.Join("\n", names.Select(s => $"o.k = {s};"));
        var source = $$"""
            type Name = {{string.Join("|", names)}};
            function column(): {k:Name} {
                const o:{k:Name, drop?:number} = {k:"v0", drop:1};
                {{writes}}
                delete o.drop;
                return o;
            }
            function dictionary(key:string) {
                const d:Record<string,Name> = { {{fields}} };
                const w:Record<string,string> = d;
                w[key] = "v1";
                const values = Object.values(d);
                delete d.k0;
                console.log(values.length, Object.entries(d).length, values.includes("v4"));
            }
            console.log(column().k);
            dictionary("k4");
            """;
        await CheckRewrite(level, source, "v31\n32 31 false\n");
    }

    // spec: CMP-HIL-006(22,47,49)
    [Theory]
    [InlineData("w.k = 'outside';")]
    [InlineData("w.k = value;")]
    [InlineData("w[key] = 'outside';")]
    public void HilAlternativesLiteralLargeFiniteWritesStillCheckEveryAlias(string write)
    {
        var names = Enumerable.Range(0, 24).Select(i => $"'v{i}'").ToArray();
        var writes = string.Join("\n", names.Select(s => $"o.k = {s};"));
        var source = $$"""
            type Name = {{string.Join("|", names)}};
            function f(key:"k"|"drop", value:string): {k:Name} {
                const o:{k:Name, drop?:string} = {k:"v0", drop:"v1"};
                {{writes}}
                const w:{k:string, drop?:string} = o;
                {{write}}
                delete o.drop;
                return o;
            }
            console.log(f("k", "outside").k);
            """;
        var result = Rewritten(4, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("delete", StringComparison.Ordinal));
    }
}
