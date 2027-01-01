namespace Caldril.TypeScript.Frontend.Tests;

// A field read before it is initialized traps NullDeref, naming the field and read site,
// as a module binding read before its declaration has run does. It never sees the zero
// of its representation, a value its type may never have had; JavaScript reads `undefined` there. A
// field that cannot be read early (its class's construction keeps `this` in) is laid out and read
// as before. From TypeScript source, on the native VM; the native = WASM parity run covers the
// kept modules (RILL_TS_KEEP_DIR).
public sealed class FieldInitializationTests
{
    private static (string, string) File(string path, string text) => (path, text);

    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // The trap's line on stderr; the program printed nothing before it.
    private static async Task<string> TrapAsync(string source, string expectedOutput = "", [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal(expectedOutput, run.StandardOutput.Replace("\r\n", "\n"));
        return run.StandardError;
    }

    private static void AssertTrap(string expected, string standardError) =>
        Assert.Contains($"trap NullDeref: {expected}", standardError, StringComparison.Ordinal);

    // A field initializer calls a method that reads a field declared after it: JavaScript prints NaN
    // (undefined * 2), and the profile used to read 0.
    [Fact]
    public async Task AMethodAFieldInitializerCallsTrapsOnALaterField()
    {
        AssertTrap("main.ts:4:28: FirstValue of width", await TrapAsync("""
            class Sizes {
              doubled = this.twice();
              width = 5;
              twice(): number { return this.width * 2; }
            }
            console.log(new Sizes().doubled);
            """));
    }

    // A field initializer runs before the constructor stores its parameter properties, so a
    // method it calls cannot read one yet.
    [Fact]
    public async Task AParameterPropertyIsReadBeforeTheConstructorStoresIt()
    {
        AssertTrap("main.ts:4:49: FirstValue of factor", await TrapAsync("""
            class Scaled {
              unit = this.scale(1);
              constructor(public factor: number) {}
              scale(value: number): number { return value * this.factor; }
            }
            console.log(new Scaled(3).unit);
            """));
    }

    // A base constructor calls a method a derived class overrides, which reads the derived
    // class's fields before their initializers have run: a number and a string, each checked.
    [Fact]
    public async Task ABaseConstructorReachesAnOverrideBeforeTheDerivedFieldsAreInitialized()
    {
        var source = """
            class Widget {
              constructor() { this.render(); }
              render(): void {}
            }
            class Label extends Widget {
              count = 3;
              text: string = "hello";
              override render(): void { console.log(FIRST); }
            }
            new Label();
            """;
        AssertTrap("main.ts:8:41: FirstValue of count", await TrapAsync(source.Replace("FIRST", "this.count")));
        AssertTrap("main.ts:8:41: FirstValue of text", await TrapAsync(source.Replace("FIRST", "this.text.length")));
    }

    // TypeScript stops the direct read at TS2565. Indirect reads
    // through methods rely on the runtime check until the field is set.
    [Fact]
    public async Task AFieldTheConstructorAssignsIsReadBeforeTheAssignment()
    {
        AssertTrap("main.ts:4:32: FirstValue of level", await TrapAsync("""
            class Gauge {
              level: number;
              constructor() { this.report(); this.level = 1; }
              report(): void { console.log(this.level); }
            }
            new Gauge();
            """));
        var direct = await Toolchain.CompileAsync("""
            class Meter {
              level: number;
              constructor() { console.log(this.level); this.level = 1; }
            }
            new Meter();
            """);
        Assert.Null(direct.Image);
        Assert.Single(direct.Diagnostics.Items, d => d.ExternalCode == "TS2565");
        Assert.Equal("1\n2\n", await RunAsync("""
            class Dial {
              level: number;
              constructor() { this.level = 1; this.report(); this.level = 2; this.report(); }
              report(): void { console.log(this.level); }
            }
            new Dial();
            """));
    }

    // An abstract field is stored by the class that implements it, after its base's constructor
    // has run.
    [Fact]
    public async Task AnAbstractFieldIsReadBeforeTheClassThatImplementsItHasInitializedIt()
    {
        AssertTrap("main.ts:4:38: FirstValue of name", await TrapAsync("""
            abstract class Shape {
              abstract name: string;
              constructor() { console.log(this.describe()); }
              describe(): string { return "a " + this.name; }
            }
            class Circle extends Shape { name = "circle"; }
            new Circle();
            """));
    }

    // Every way to read a field is checked: through an interface (the class's accessor for the
    // view), by destructuring `this`, and in a compound assignment.
    [Fact]
    public async Task ReadsThroughAViewDestructuringAndCompoundAssignmentAreChecked()
    {
        AssertTrap("main.ts:7:43: FirstValue of size", await TrapAsync("""
            interface Sized { readonly size: number }
            function measure(value: Sized): number { return value.size; }
            class Base { constructor() { this.register(); } register(): void {} }
            class Item extends Base {
              label = "item";
              size = 3;
              override register(): void { console.log(measure(this)); }
            }
            new Item();
            """));
        AssertTrap("main.ts:5:39: FirstValue of x", await TrapAsync("""
            class Base { constructor() { this.register(); } register(): void {} }
            class Point extends Base {
              x = 1;
              y = 2;
              override register(): void { const { x, y } = this; console.log(x + y); }
            }
            new Point();
            """));
        AssertTrap("main.ts:4:20: FirstValue of total", await TrapAsync("""
            class Tally {
              first = this.bump();
              total = 0;
              bump(): number { this.total += 1; return this.total; }
            }
            new Tally();
            """));
    }

    // `this` passed to a function during construction: that function's read is checked, and once
    // the object is constructed every read sees the field's value.
    [Fact]
    public async Task ThisPassedOutDuringConstructionIsCheckedThereAndReadNormallyAfter()
    {
        AssertTrap("main.ts:1:51: FirstValue of balance", await TrapAsync("""
            function audit(account: Account): number { return account.balance; }
            class Account {
              opened = audit(this);
              balance = 10;
            }
            new Account();
            """));
        Assert.Equal("1 10\n15\n", await RunAsync("""
            const ledger: Account[] = [];
            function register(account: Account): number { ledger.push(account); return ledger.length; }
            class Account {
              id = register(this);
              balance = 10;
              deposit(amount: number): void { this.balance += amount; }
            }
            const account = new Account();
            console.log(account.id + " " + ledger[0].balance);
            account.deposit(5);
            console.log(account.balance);
            """));
    }

    // Declare the field before prepare runs. A later declaration would reset it to undefined.
    [Fact]
    public async Task AFieldAMethodStoredFirstIsReadAsStored()
    {
        Assert.Equal("9\n2\n", await RunAsync("""
            class Late {
              second: number;
              first = this.prepare();
              constructor() { this.show(); this.second = 2; this.show(); }
              show(): void { console.log(this.second); }
              prepare(): number { this.second = 9; return 1; }
            }
            new Late();
            """));
    }

    // A field declared without an initializer whose type holds the absent value holds it until
    // assigned, so an early read reads `undefined`: no check.
    [Fact]
    public async Task AFieldWhoseTypeHoldsTheAbsentValueReadsUndefinedUntilAssigned()
    {
        Assert.Equal("undefined\nset\n", await RunAsync("""
            class Base { constructor() { this.show(); } show(): void {} }
            class Tagged extends Base {
              note?: string;
              override show(): void { console.log(this.note); }
            }
            const tagged = new Tagged();
            tagged.note = "set";
            tagged.show();
            """));
    }

    [Fact]
    public async Task AConstructorCanUseEachFieldAfterItsStore()
    {
        Assert.Equal("6\n", await RunAsync("""
            class Plain {
              x = 1;
              y = this.x + 1;
              constructor(public z: number) { this.total = this.x + this.y + this.z; }
              total: number;
              sum(): number { return this.total; }
            }
            console.log(new Plain(3).sum());
            """));
        AssertTrap("main.ts:4:27: FirstValue of y", await TrapAsync("""
            class Leaking {
              x = this.read();
              y = 2;
              read(): number { return this.y; }
            }
            console.log(new Leaking().x);
            """));
    }

    // An arrow function a field holds uses `this` only when it is called: making and storing it
    // checks nothing, and a construction that calls it before a field's store checks that field.
    [Fact]
    public async Task AnArrowFunctionFieldCountsWhereItIsCalled()
    {
        const string source = """
            class Button {
              onClick = () => this.label + "!";
              label: string;
              handler: () => number;
              constructor(label: string) { this.handler = () => this.label.length; this.label = label; }
            }
            const button = new Button("ok");
            console.log(button.onClick() + " " + button.handler());
            """;
        Assert.Equal("ok! 2\n", await RunAsync(source));
        AssertTrap("main.ts:2:16: FirstValue of level", await TrapAsync("""
            class Gauge {
              read = () => this.level * 2;
              first = this.read();
              level = 4;
            }
            console.log(new Gauge().first);
            """));
    }

    // A generic class's parameter property, read by a method a field initializer calls.
    [Fact]
    public async Task AGenericClassIsCheckedToo()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Box<T> {
              first = this.peek();
              constructor(public value: T) {}
              peek(): T { return this.value; }
            }
            console.log(new Box<number>(3).first * 2);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.StandardOutput);
        Assert.Contains("trap TypeMismatch: main.ts:6:13: expected Number", run.StandardError);
    }

    // Another project's class: an importer's code that the library's construction calls is
    // checked as the library's own code is, through the flag the library lays out beside the
    // field, and an importer's store sets it.
    [Fact]
    public async Task AnotherProjectsFieldIsCheckedWhereItsConstructionCallsTheImporter()
    {
        var widgets = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Widgets", [],
            File("widget.ts", """
                export class Widget {
                    size: number;
                    constructor(built: (widget: Widget) => void) { built(this); this.size = 3; }
                    grow(): void { this.size += 1; }
                }
                """));
        var early = await TypeScriptProjects.RunAsync(TestLevel.Level3, [widgets], [File("app.ts", """
            import { Widget } from "Widgets/widget.ts";
            new Widget(widget => console.log(widget.size));
            """)], expectedTrap: "NullDeref");
        Assert.NotEqual(0, early.ExitCode);
        Assert.Contains("trap NullDeref: app.ts:2:34: FirstValue of size", early.StandardError, StringComparison.Ordinal);
        var stored = await TypeScriptProjects.RunAsync(TestLevel.Level3, [widgets], [File("app.ts", """
            import { Widget } from "Widgets/widget.ts";
            const made = new Widget(widget => { widget.size = 7; console.log(widget.size); });
            made.grow();
            console.log(made.size);
            """)]);
        Assert.Equal("", stored.StandardError);
        Assert.Equal("7\n4\n", stored.StandardOutput);
    }
}
