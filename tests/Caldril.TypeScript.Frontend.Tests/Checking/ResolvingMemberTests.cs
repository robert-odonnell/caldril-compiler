using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ResolvingMemberTests
{
    [Fact]
    public void ClearingALinkKeepsItsNeighbors()
    {
        var links = new LinkTable<Symbol>();
        var one = new Symbol(SymbolFlags.Property, "one");
        var two = new Symbol(SymbolFlags.Property, "two");
        links.Set(9, one);
        links.Set(9, null);
        links.Set(11, two);
        Assert.Null(links.Get(9));
        links.Set(9, one);
        links.Set(11, null);
        links.Set(8, two);
        Assert.Null(links.Get(11));
        Assert.Same(one, links.Get(9));
        Assert.Same(two, links.Get(8));
        links.Set(11, two);
        Assert.Same(two, links.Get(11));
    }

    [Fact]
    public void RepeatedInstantiationsKeepTheirInheritedMembers()
    {
        const string source = """
            interface Base<T> { first: T; second: T }
            interface Child<T> extends Base<T> { own: T }
            interface Leaf<T> extends Child<T> { last: T }
            declare const a: Leaf<string>, b: Leaf<number>;
            const warm = a.first;
            const second = b.second;
            const first = b.first;
            const again = a.second;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        foreach (var name in new[] { "second", "first", "warm", "again" })
            Assert.Equal(new TypeScriptTypeInfo(name is "first" or "second" ? "number" : "string", false),
                analysis.TypeAt("main.ts", source.IndexOf(name + " =", StringComparison.Ordinal)));
    }

    [Fact]
    public void NodeLinksKeepTheirIdentityWhenNearbyIdsAreAdded()
    {
        var links = new LinkTable<NodeLinks>();
        int[] ids = [.. Enumerable.Range(0, 128).OrderBy(i => i * 31 % 128), 4095, 4096, int.MaxValue, int.MinValue];
        var expected = ids.ToDictionary(id => id, links.GetOrCreate);
        Assert.Distinct(expected.Values);
        foreach (var (id, original) in expected)
        {
            Assert.Same(original, links.Get(id));
            Assert.Same(original, links.GetOrCreate(id));
        }
        Assert.Null(links.Get(4094));
        Assert.Null(links.Get(8192));
    }

    [Fact]
    public void InstantiationsShareTheTablesButKeepTheirOwnAssignments()
    {
        var checker = new Checker([], new CompilerOptions { Strict = true });
        var parameter = checker.NewTypeParameter(null);
        var source = new Symbol(SymbolFlags.Property, "item") { Members = new(), Declarations = [] };
        checker.ValueSymbolLinksOf(source).ResolvedType = parameter;
        var item = checker.InstantiateSymbol(source, TypeMapper.NewTypeMapper([parameter], [checker.StringType]))!;
        Assert.NotSame(source, item);
        Assert.Same(source.Members, item.Members);
        Assert.Same(source.Declarations, item.Declarations);
        source.Parent = new Symbol(SymbolFlags.Interface, "Box");
        Assert.Null(item.Parent);
        item.Members = null;
        Assert.NotNull(source.Members);
        Assert.Same(checker.StringType, checker.GetTypeOfSymbol(item));
        Assert.Same(parameter, checker.GetTypeOfSymbol(source));
    }

    [Fact]
    public void TuplePropertiesKeepTheirOrderAndIdentityWhenReadBackwards()
    {
        var checker = new Checker([], new CompilerOptions { Strict = true });
        var pair = checker.CreateTupleTypeEx([checker.StringType, checker.NumberType],
            [new(ElementFlags.Required, null), new(ElementFlags.Optional, null)], true);
        var members = checker.ResolveStructuredTypeMembers(pair).Members!;
        var second = members.Get("1")!;
        var first = members.Get("0")!;
        Assert.True(first.Id < second.Id);
        var declared = pair.TargetTupleType().DeclaredMembers!;
        Assert.True(declared.Get("1")!.Id < declared.Get("length")!.Id);
        Assert.Same(declared.Get("length"), members.Get("length"));
        Assert.Same(declared.Get("1"), checker.ValueSymbolLinksOf(second).Target);
        Assert.Same(checker.StringType, checker.GetTypeOfSymbol(first));
        Assert.True((second.Flags & SymbolFlags.Optional) != 0);
        Assert.True((checker.GetCheckFlags(second) & CheckFlags.Readonly) != 0);
        Assert.Same(second, checker.GetPropertiesOfType(pair)[1]);
        Assert.Same(first, members.All().First().Value);
        Assert.Null(members.Get("01"));
        Assert.Null(members.Get("2"));
        Assert.Null(members.Get("-0"));
    }

    // compiler/circularDeclaredPropertyAccess.ts. A base argument reads a
    // declared property before the derived interface's layout is complete.
    [Fact]
    public void RecursiveSchemaReadsDeclaredMemberDuringBaseInstantiation()
    {
        const string source = """
            interface Box<I = unknown> { input: I }
            interface Schema { data: Box }
            type Fields<V extends Schema> = V extends unknown ? { [k: string]: V["data"]["input"] } : never;
            interface Table<V extends Schema> extends Schema { data: Box<Fields<V>> }
            interface Choice<T extends readonly Schema[]> extends Box<T[number]["data"]["input"]> {}
            interface Union<T extends readonly Schema[]> extends Schema { data: Choice<T> }
            type JsonFields = { [k: string]: JsonFields };
            type Base = Union<[Table<Json>]>;
            type Info = Base["data"];
            interface JsonInfo extends Info { input: JsonFields }
            interface Json extends Base { data: JsonInfo }
            declare const json: Json;
            const result = json.data.input;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("schema.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal(new TypeScriptTypeInfo("JsonFields", false),
            analysis.TypeAt("schema.ts", source.IndexOf("result", StringComparison.Ordinal)));
    }

    [Fact]
    public void InheritedMemberReadsPolymorphicThis()
    {
        const string source = """
            interface Base { kind: string; value: this["kind"] }
            interface Tag { value: "tag" }
            type Both = Base & Tag;
            interface Tagged extends Both { kind: "tag" }
            interface Derived extends Tagged {}
            declare const d: Derived;
            const result = d.value;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal(new TypeScriptTypeInfo("\"tag\"", false),
            analysis.TypeAt("main.ts", source.IndexOf("result", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("interface A extends B {} interface B extends A {}", "TS2310")]
    [InlineData("interface A { value: A['value'] }", "TS2502")]
    public void UnresolvedCyclesAreStillDiagnosed(string source, string expected)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == expected);
    }
}
