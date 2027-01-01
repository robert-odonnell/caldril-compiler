namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericCarrierTests
{
    private const string Library = """
        type Box<T> = { readonly value: T };
        function box<T>(value: T): Box<T> { return { value }; }
        function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
        """;

    [Fact]
    public async Task TupleBuiltInsideGenericBoxOpensAtItsInstantiatedCarrier()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            function pairBox<A, B>(a: A, b: B): Box<[A, B]> { return box<[A, B]>([a, b]); }
            console.log(open(pairBox(1, 2), ([a, b]) => String(a + b)));
            console.log(open(pairBox(1, "two"), ([a, b]) => String(a) + b));
            const p: [number, number] = [1, 2];
            console.log(open(box(p), ([a, b]) => String(a + b)));
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("3\n1two\n3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A template's `T | undefined` leaves its carrier through one checked cast, whatever T is.
    [Fact]
    public async Task ANarrowedTypeParameterIsTheValueThatWentIn()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Named { readonly name: string }
            class Cat implements Named { constructor(readonly name: string) {} }
            function orElse<T>(value: T | undefined, other: T): T { return value !== undefined ? value : other; }
            const cat: Named = new Cat("Tom");
            const list = [1, 2];
            const f = (x: number) => x + 1;
            console.log(orElse<number>(3.5, 0), orElse<string>("s", ""), orElse<boolean>(true, false));
            console.log(orElse<number | string>(7, "x"), orElse<number | string>("y", 0), orElse<unknown>(4, 0) === 4);
            console.log(orElse<Named>(cat, new Cat("Kit")) === cat, orElse<unknown>(cat, 0) === cat);
            console.log(orElse<number[]>(list, []) === list, orElse<(x: number) => number>(f, f)(1));
            console.log(orElse<string | null>(undefined, "none"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3.5 s true\n7 y true\ntrue true\ntrue 2\nnone\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task DirectTupleUsesTheSameArrayInASpecializedSlot()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function tuple<A, B>(a: A, b: B): [A, B] { return [a, b]; }
            function first<T>(xs: [T, T]): T { return xs[0]; }
            function change(xs: [number, number]): void { xs[1] = 9; }
            const t = tuple(1, 2);
            console.log(String(t[0] + t[1]) + " " + String(first(tuple(3, 4))));
            change(t);
            console.log(t[1]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 3\n9\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("(T | undefined)[]", "[v]")]
    [InlineData("Map<string, T | undefined>", "new Map<string,T | undefined>().set('x',v)")]
    [InlineData("Set<T | undefined>", "new Set<T | undefined>().add(v)")]
    [InlineData("(x:T) => T | undefined", "(x:T) => x")]
    [InlineData("Cell<T | undefined>", "new Cell<T | undefined>(v)")]
    public async Task NestedNullableArgumentUsesTheInstantiatedCarrier(string payload, string build)
    {
        var source = Library + "\n" + $$"""
            class Cell<T> { value:T; constructor(v:T){this.value=v;} }
            function make<T>(v:T): Box<{{payload}}> { return box<{{payload}}>({{build}}); }
            const nested = make<string>("x");
            console.log(nested === nested);
            """;
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AliasedNestedTupleForwardsItsWitnessWithoutTupleSyntaxAtTheCall()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Matching<L,R> { readonly pairs:[L,R][]; }
            function make<L,R>(a:L,b:R):Matching<L,R> {
              const pairs:[L,R][] = [];
              pairs.push([a,b]);
              return {pairs};
            }
            function forward<L,R>(a:L,b:R) { return make(a,b); }
            const m = forward("left","right");
            console.log(m.pairs.map(([l,r]) => l + ":" + r).join(","));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("left:right\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ExplicitAbsenceAndImplicitOpenAbsenceKeepDifferentTupleSlots()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            function both<A,B>(a:A,b:B): {plain:Box<[A,B]>; absent:Box<[A | undefined,B]>} {
              return {plain:box<[A,B]>([a,b]), absent:box<[A | undefined,B]>([undefined,b])};
            }
            const r = both(1,2);
            console.log(open(r.plain, ([a,b])=>a+b));
            console.log(open(r.absent, ([a,b])=>(a ?? 5)+b));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n7\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("""
        function pair<X,Y>(a:X,b:Y):Box<[X,Y]>;
        function pair<A,B>(a:A,b:B):Box<[A,B]> { return box<[A,B]>([a,b]); }
        console.log(open(pair(1,2), ([a,b]) => a+b));
        """)]
    [InlineData("""
        class Factory {
          pair<X,Y>(a:X,b:Y):Box<[X,Y]>;
          pair<A,B>(a:A,b:B):Box<[A,B]> { return box<[A,B]>([a,b]); }
        }
        console.log(open(new Factory().pair(1,2), ([a,b]) => a+b));
        """)]
    public async Task OverloadRenamesTheImplementationTupleBinders(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Library + "\n" + source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("""
        interface Factory<T> { make<U>(t:T, u:U): Box<[T,U]>; }
        const f:Factory<number> = { make<U>(t:number, u:U): Box<[number,U]> {
          return box<[number,U]>([t,u]);
        }};
        console.log(open(f.make(1,2), ([a,b]) => a+b));
        """)]
    public async Task StoredMethodGivesTheContainerItsSignatureShows(string source)
    {
        Assert.Equal("3\n", (await Toolchain.CompileAndRunAsync(Library + "\n" + source)).StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task StoredMethodUsesTheWitnessCapturedWithItsReceiver()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + "\n" + """
        interface Factory { make<U>(v:string): Box<(string|undefined)[]>; }
        class Base<T> { make<U>(v:T): Box<(T|undefined)[]> { return box<(T|undefined)[]>([v]); } }
        class Strings extends Base<string> {}
        function read(f:Factory) { console.log(f.make<number>("x").value[0]); }
        read(new Strings());
        """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("x\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task DirectFieldKeepsItsElementCarrierAtALaterLiteral()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            class Pair<A,B> {
              readonly value:[A,B];
              constructor(a:A,b:B) { this.value=[a,b]; }
            }
            const p = new Pair(1,2);
            const b:Box<[number,number]> = {value:p.value};
            console.log(open(b, ([a,b]) => a+b));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("new Store(1,2,out);")]
    [InlineData("class Child<A,B> extends Store<A,B> {} new Child(1,2,out);")]
    public async Task ConstructorChecksABoxWrittenThroughItsArgument(string construct)
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            class Store<A,B> {
              constructor(a:A,b:B,out:{item:Box<[A,B]>}) { out.item={value:[a,b]}; }
            }
            const out:{item:Box<[number,number]>} = {item:{value:[0,0]}};
            """ + construct + "console.log(open(out.item, ([a,b]) => a+b));");
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ExtendingAGenericClassInstantiatesItsInheritedFieldContract()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            class Base<T> {
              readonly field:Box<(T|undefined)[]>;
              constructor(v:T) { this.field=box<(T|undefined)[]>([v]); }
            }
            class Strings extends Base<string> { constructor() { super("x"); } }
            console.log(new Strings().field.value[0]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("x\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AFixedInterfaceSlotUsesTheReceiverWitnessInAGenericResult()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """
            interface Items<T> { items():Box<(T|undefined)[]>; }
            class Stored<T> implements Items<T> {
              item:T;
              constructor(item:T) { this.item=item; }
              items():Box<(T|undefined)[]> { return box<(T|undefined)[]>([this.item]); }
            }
            const view:Items<string> = new Stored("x");
            console.log(view.items().value[0]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("x\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task FixedInheritedStructuralMethodUsesItsInstantiatedVirtualSlot()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Reader { read(s:string):string; }
            class Base<T> { read(s:T):T { return s; } }
            class Strings extends Base<string> {}
            class Upper extends Strings { override read(s:string):string { return "upper " + s; } }
            function read(r:Reader) { console.log(r.read("x")); }
            read(new Strings());
            read(new Upper());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("x\nupper x\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task FixedInheritedStructuralMethodChecksTheOriginalContainer()
    {
        var run = await Toolchain.CompileAndRunAsync(Library + """

            interface Factory { make(v:string):Box<(string|undefined)[]>; }
            class Base<T> { make(v:T):Box<(T|undefined)[]> { return box<(T|undefined)[]>([v]); } }
            class Strings extends Base<string> {}
            function read(f:Factory) { console.log(f.make("x").value[0]); }
            read(new Strings());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("x\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    public static TheoryData<string, string> Matrix()
    {
        var data = new TheoryData<string, string>();
        foreach (var compound in new[] { "array", "tuple", "shape", "map", "set", "function", "nested", "optional" })
            foreach (var route in new[] { "field", "result", "callback", "member" })
                data.Add(compound, route);
        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task CompoundSurvivesInstantiation(string compound, string route)
    {
        var (type, build, read) = compound switch
        {
            "array" => ("A[]", "[a]", "v[0]"),
            "tuple" => ("[A, B]", "[a,b]", "v[0] + v[1]"),
            "shape" => ("{ readonly a: A }", "{a}", "v.a"),
            "map" => ("Map<A, B>", "new Map<A,B>().set(a,b)", "v.get(1)"),
            "set" => ("Set<A>", "new Set<A>().add(a)", "v.has(1)"),
            "function" => ("(x:A) => B", "(x:A) => b", "v(1)"),
            "nested" => ("Box<Box<[A,B]>>", "box(box<[A,B]>([a,b]))", "v.value.value[0] + v.value.value[1]"),
            "optional" => ("A | undefined", "a", "v"),
            _ => throw new ArgumentOutOfRangeException(nameof(compound)),
        };
        var consume = $"console.log(String({read}));";
        var program = route switch
        {
            "field" => $$"""
                class Holder<A,B> {
                  readonly value: {{type}};
                  constructor(a:A,b:B) { this.value = {{build}}; }
                }
                const v = new Holder<number,number>(1,2).value;
                {{consume}}
                """,
            "result" => $$"""
                function make<A,B>(a:A,b:B): {{type}} { return {{build}}; }
                const v = make<number,number>(1,2);
                {{consume}}
                """,
            "callback" => $$"""
                function visit<A,B>(a:A,b:B,f:(value:{{type}})=>void):void {
                  const item: {{type}} = {{build}};
                  f(item);
                }
                visit<number,number>(1,2,v => { {{consume}} });
                """,
            "member" => $$"""
                function make<A,B>(a:A,b:B):Box<{{type}}> { return box<{{type}}>({{build}}); }
                open(make<number,number>(1,2), v => { {{consume}} return 0; });
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(route)),
        };
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Library + "\n" + program, $"Carrier-{compound}-{route}");
        Assert.True(run.ExitCode == 0, run.StandardError);
        var expected = compound switch { "tuple" or "nested" => "3", "map" or "function" => "2", "set" => "true", _ => "1" };
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
