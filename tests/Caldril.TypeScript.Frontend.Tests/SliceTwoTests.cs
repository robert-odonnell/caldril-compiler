namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SliceTwoTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private const string Shapes = """
        class Shape {
          protected readonly name: string;
          private count: number = 0;
          constructor(name: string) { this.name = name; }
          area(): number { return 0; }
          describe(): string {
            this.count += 1;
            return this.name + " #" + this.count;
          }
        }
        class Circle extends Shape {
          radius: number;
          constructor(radius: number) {
            super("circle");
            this.radius = radius;
          }
          override area(): number { return 3 * this.radius * this.radius; }
        }
        class Square extends Shape {
          side: number = 2;
          override area(): number { return this.side * this.side; }
          override describe(): string { return "square: " + super.describe(); }
        }
        """;

    [Fact]
    public async Task MethodsDispatchVirtuallyThroughTheBaseType()
    {
        var output = await RunAsync(Shapes + """
            function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
            const c = new Circle(2);
            const s: Shape = new Square("sq");
            console.log(c.area());
            console.log(s.area());
            console.log(total(c, s));
            """);
        Assert.Equal("12\n4\n16\n", output);
    }

    [Fact]
    public async Task FieldsKeepTheirStateAndSuperCallsTheBaseImplementation()
    {
        var output = await RunAsync(Shapes + """
            const c = new Circle(2);
            const s: Shape = new Square("sq");
            console.log(c.describe());
            console.log(c.describe());
            console.log(s.describe());
            c.radius = 10;
            const alias: Shape = c;
            console.log(alias.area());
            """);
        Assert.Equal("circle #1\ncircle #2\nsquare: sq #1\n300\n", output);
    }

    [Fact]
    public async Task InstanceOfTestsTheRuntimeClassAndEqualityIsIdentity()
    {
        var output = await RunAsync(Shapes + """
            const c = new Circle(2);
            const s: Shape = new Square("sq");
            console.log(s instanceof Square);
            console.log(s instanceof Circle);
            console.log(c instanceof Shape);
            const same: Shape = c;
            console.log(same === c);
            console.log(same === s);
            console.log(new Circle(1) === new Circle(1));
            """);
        Assert.Equal("true\nfalse\ntrue\ntrue\nfalse\nfalse\n", output);
    }

    [Fact]
    public async Task FieldsOfEveryKindAndObjectsInFields()
    {
        var output = await RunAsync("""
            class Item {
              label: string;
              weight: number;
              done: boolean = false;
              constructor(label: string, weight: number) {
                this.label = label;
                this.weight = weight;
              }
            }
            class Pair {
              left: Item;
              right: Item;
              constructor(left: Item, right: Item) { this.left = left; this.right = right; }
            }
            const pair = new Pair(new Item("head", 1.5), new Item("tail", 2.25));
            pair.left.done = true;
            console.log(pair.left.label + " " + pair.left.weight + " " + pair.left.done);
            console.log(pair.right.label + " " + pair.right.weight + " " + pair.right.done);
            const right = pair.right;
            right.weight *= 2;
            console.log(pair.right.weight);
            pair.right = pair.left;
            console.log(pair.right === pair.left);
            """);
        Assert.Equal("head 1.5 true\ntail 2.25 false\n4.5\ntrue\n", output);
    }

    [Fact]
    public async Task AClassWithoutAConstructorTakesItsBasesParameters()
    {
        var output = await RunAsync("""
            class Base {
              tag: string;
              constructor(tag: string) { this.tag = tag; }
            }
            class Derived extends Base {
              extra: number = 3;
            }
            const d = new Derived("t");
            console.log(d.tag + d.extra);
            """);
        Assert.Equal("t3\n", output);
    }

    [Fact]
    public async Task ASubclassCanOverrideAMethodAndShadowAnInheritedStatic()
    {
        Assert.Equal("2 1 2\n", await RunAsync("""
            class A { static s = 1; m(): number { return 1; } }
            class B extends A { m(): number { return 2; } }
            B.s = 2;
            const a: A = new B();
            console.log(a.m(), A.s, B.s);
            """));
    }

    [Theory]
    [InlineData("class A { private x: number = 1; } console.log(new A().x);", "is private and only accessible within class 'A'")]
    [InlineData("class A { protected x: number = 1; } console.log(new A().x);", "is protected and only accessible")]
    [InlineData("class A { readonly x: number = 1; m(): void { this.x = 2; } }", "because it is a read-only property")]
    [InlineData("class A { x: number; }", "has no initializer and is not definitely assigned")]
    [InlineData("class A { override m(): number { return 1; } }", "cannot have an 'override' modifier")]
    [InlineData("class A { m(): number { return 1; } } class B extends A { override m(): string { return \"\"; } }", "not assignable to the same property in base type")]
    [InlineData("class A { constructor(x: number) { } } class B extends A { constructor() { console.log(1); } }", "Constructors for derived classes must contain a 'super' call.")]
    [InlineData("class A { } const a = new A(); console.log(a.missing);", "Property 'missing' does not exist on type 'A'")]
    [InlineData("class A { constructor(x: number) { } } const a = new A();", "Expected 1 arguments, but got 0")]
    [InlineData("class A { a: number = 1; } class B { b: number = 1; } const a: A = new B();", "Property 'a' is missing in type 'B' but required in type 'A'")]
    [InlineData("class A { } class B { } const a: A = new B();", "Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'B' and the destination is 'A'. Construct an object with the declared fields.")]
    [InlineData("function f(): void { console.log(this); }", "'this' implicitly has type 'any'")]
    [InlineData("class A extends A { }", "referenced directly or indirectly in its own base expression")]
    [InlineData("class A { } A();", "Did you mean to include 'new'")]
    [InlineData("class A implements B { }", "Cannot find name 'B'")]
    public async Task ClassErrorsAreReportedAtTheirSource(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task StringsJoinFormattedNumbersAndBooleans()
    {
        var output = await RunAsync("""
            const n = 2.5;
            console.log("n=" + n);
            console.log(1 + "x" + true);
            console.log(1 + 2 + "x");
            console.log("" + 1e21 + " " + (0.1 + 0.2));
            """);
        Assert.Equal("n=2.5\n1xtrue\n3x\n1e+21 0.30000000000000004\n", output);
    }
}
