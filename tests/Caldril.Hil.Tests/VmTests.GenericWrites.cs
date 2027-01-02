using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private const string NumberCell = """
        interface Cell<T> { item:T }
        const numberCell:Cell<number> = {item:1};

        """;

    public static TheoryData<string> UnsafeParameterWrites =>
        [
            """
            function run<T extends {n:number|string}>(p:T) {
                const alias:{n:number|string} = p;
                alias.n = "bad";
            }
            const x = {n:1};
            run(x);
            try { console.log(x.n.toFixed(1)); } catch { console.log("threw"); }
            """,
            """
            interface Loose { n:number|string }
            function change(x:Loose, value:number|string) { x.n = value; }
            function relay(x:Loose, value:number|string) { change(x, value); }
            function run<T extends Loose>(x:T) { relay(x, "bad"); }
            run({n:1});
            """,
            """
            function change(x:{n:any}) { x.n = "bad"; }
            function run<T extends {n:number|string}>(x:T) {
                const update = () => change(x);
                update();
            }
            run({n:1});
            """,
            """
            interface Box<T> { inner:T }
            function change(box:{inner:{item:any}}) { box.inner.item = "bad"; }
            function run<T extends {item:number|string}>(box:Box<T>) { change(box); }
            const x = {item:1};
            run({inner:x});
            try { console.log(x.item.toFixed(1)); } catch { console.log("threw"); }
            """,
            NumberCell + """
                function change(w:Cell<string|number>) { w.item = "bad"; }
                function f<T extends string|number>(x:Cell<T>) { change(x); }
                f(numberCell);
                """,
            NumberCell + """
                function f<T extends string|number>(x:Cell<T>) {
                    const w:Cell<any> = x;
                    w.item = "bad";
                }
                f(numberCell);
                """,
            NumberCell + """
                function change(w:Cell<string|number>[]) {
                    const item = w.pop();
                    if (item !== undefined) item.item = "bad";
                }
                function f<T extends string|number>(xs:Cell<T>[]) { change(xs); }
                f([numberCell]);
                """,
            """
            function f<T extends string|number>(xs:T[]) {
                const w:(string|number)[] = xs;
                w.push("bad");
            }
            const xs:number[] = [1];
            f(xs);
            """,
            """
            class Box<T extends number|string> {
                constructor(public item:T) {}
                change() {
                    const other:{item:string|number} = this;
                    other.item = "bad";
                }
            }
            new Box(1).change();
            """,
            NumberCell + """
                let saved:Cell<number|string> = {item:0};
                function f<T extends number|string>(x:Cell<T>, value:T, keep:boolean) {
                    const alias:Cell<number|string> = x;
                    if (keep) saved = alias;
                    else saved.item = value;
                }
                f(numberCell, 1, true);
                f({item:"x"}, "bad", false);
                console.log(numberCell.item);
                """,
            """
            let saved:(string|number)[] = [];
            function f<T extends string|number>(xs:T[], value:T, keep:boolean) {
                if (keep) saved = xs;
                else saved.push(value);
            }
            const xs:number[] = [1];
            f(xs, 2, true);
            f(["x"], "bad", false);
            console.log(xs.join());
            """,
        ];

    // spec: CMP-HIL-004(5), CMP-HIL-006(12,52)
    [Theory]
    [MemberData(nameof(UnsafeParameterWrites))]
    public void HilAlternativesSharedFieldsCannotWriteTheConstraintBackToT(string source)
    {
        foreach (var level in new[] { 2, 3, 4 })
        {
            var plain = AtLevel(level, source);
            Assert.Null(plain.Image);
            Assert.Contains(plain.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Message.Contains("through an incompatible type", StringComparison.Ordinal));
            RefusesSharedView(level, source);
        }
    }

    // spec: CMP-HIL-004(5), CMP-HIL-006(12,15)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesSharedFieldsCheckOnlyTheWritesThatReachTheParameter(int level)
    {
        const string source = """
            interface Loose { n:number|string }
            function change(x:Loose, value:number|string) { x.n = value; }
            function relay(x:Loose, value:number|string) { change(x, value); }
            function retain(x:Loose) { x.n = x.n; }
            function run<T extends Loose>(x:T) {
                const other:Loose = {n:0};
                relay(other, "other");
                relay(x, 4);
                retain(x);
                console.log(other.n);
            }
            const x = {n:1};
            run(x);
            console.log(x.n.toFixed(1));
            """;
        const string expected = "other\n4.0\n";
        await CheckLinkedOutput(ImageOf(AtLevel(level, source)), expected);
        await CheckLinkedOutput(ImageOf(Rewritten(level, source)), expected);
    }

    // spec: CMP-HIL-004(5), CMP-HIL-006(12,52)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesSharedFieldsCanWriteTheSameTAndReadItsConstraint(int level)
    {
        const string source = """
            interface Cell<T> { item:T }
            function show(w:Cell<string|number>) { console.log(w.item); }
            function change<T extends string|number>(b:Cell<T>, value:T) {
                const w:Cell<string|number> = b;
                w.item = value;
                show(b);
            }
            function append<T extends string|number, U extends T>(xs:T[], value:U) {
                const w:(string|number)[] = xs;
                w.push(value);
            }
            function other(w:Cell<string|number>) { w.item = "other"; }
            const b:Cell<number> = {item:2};
            change(b, 17);
            const same:Cell<string|number> = {item:1};
            other(same);
            const list:number[] = [1];
            append(list, 3);
            console.log(b.item, same.item, list.join());
            """;
        await CheckLinkedOutput(ImageOf(AtLevel(level, source)), "17\n17 other 1,3\n");
        await CheckLinkedOutput(ImageOf(Rewritten(level, source)), "17\n17 other 1,3\n");
    }

    // spec: CMP-HIL-006(51,52)
    [Theory]
    [InlineData("xs.pop();")]
    [InlineData("xs.shift();")]
    [InlineData("xs.splice(0, 1);")]
    [InlineData("xs.reverse().pop();")]
    public async Task HilAlternativesSharedFieldsCanDiscardAnItemWithoutExposingItsType(string removal)
    {
        var source = $$"""
            interface Cell<T> { item:T }
            function discard(xs:Cell<number|string>[]) { {{removal}} }
            function separate(other:Cell<number|string>) { other.item = "separate"; }
            function run<T extends number|string>(xs:Cell<T>[]) { discard(xs); }
            const b:Cell<number> = {item:1};
            const xs:Cell<number>[] = [b];
            run(xs);
            const other:Cell<string|number> = {item:2};
            separate(other);
            console.log(b.item, xs.length, other.item);
            """;
        await CheckRewrite(4, source, "1 0 separate\n");
    }
}
