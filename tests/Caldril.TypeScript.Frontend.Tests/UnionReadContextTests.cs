namespace Caldril.TypeScript.Frontend.Tests;

// Put the same read in each context, in both orders of the union.
// Running both arms also checks that a receiver and a getter are each evaluated once.
public sealed class UnionReadContextTests
{
    private static readonly (string Declaration, string Type, string Value)[] Cases =
    [
        ("", "{ a: number, readonly value: number }", "{ a: 0, value: N }"),
        ("", "{ readonly value: number, b: boolean }", "{ value: N, b: true }"),
        ("interface C { c: string; readonly value: number }", "C", "{ c: '', value: N }"),
        ("class D { d = 1; readonly value = N; }", "D", "new D()"),
        ("class E { readonly value = N; e = true; }", "E", "new E()"),
        ("class F { f = 0; get value(): number { gets++; return N; } }", "F", "new F()"),
        ("class G<T> { g = 0; constructor(public readonly value: T) {} }", "G<number>", "new G(N)"),
        ("interface H<T> { h: boolean; readonly value: T }", "H<number>", "{ h: false, value: N }"),
        ("type I = { readonly value: number; i: number }", "I", "{ value: N, i: 1 }"),
        ("class J { j = ''; readonly value = N; }", "J", "new J()"),
        ("class K { k = true; get value(): number { gets++; return N; } }", "K", "new K()"),
    ];

    public static IEnumerable<object[]> Pairs() =>
        from i in Enumerable.Range(0, Cases.Length)
        from j in Enumerable.Range(0, Cases.Length)
        where i != j
        select new object[] { i, j };

    [Theory, MemberData(nameof(Pairs)), Trait("Tier", "Weekly")]
    public async Task ReadsAgree(int i, int j)
    {
        var (left, a, first) = Cases[i];
        var (right, b, second) = Cases[j];
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            let gets = 0;
            let calls = 0;
            {{left.Replace("N", "3")}}
            {{right.Replace("N", "7")}}
            type Pair = {{a}} | {{b}};
            function take(x: Pair): Pair { calls++; return x; }
            function maybe(x: Pair | undefined): Pair | undefined { calls++; return x; }
            function read(x: Pair) {
              const { value } = take(x);
              const { value: alias } = take(x);
              let assigned = 0;
              ({ value: assigned } = take(x));
              const local = take(x).value;
              const list = [take(x)["value"]];
              const box = { n: take(x).value };
              console.log(value, alias, assigned, local, list[0], box.n,
                take(x).value, take(x)["value"], take(x)[`value`],
                maybe(x)?.value, maybe(x)?.["value"], maybe(x)?.[`value`],
                take(x).value + 0, take(x)["value"] * 1, take(x).value ?? 0,
                maybe(x)?.value ?? 0, maybe(x)?.["value"] ?? 0,
                String(take(x).value), String(take(x)["value"]),
                (take(x)).value, (take(x))["value"], take(x)!.value, take(x)!["value"]);
              console.log(calls, gets);
              calls = gets = 0;
            }
            read({{first.Replace("N", "3")}});
            read({{second.Replace("N", "7")}});
            console.log(maybe(undefined)?.value, maybe(undefined)?.["value"], calls);
            """, $"UnionRead-{i}-{j}");
        static string Expected(int index, int value) =>
            string.Join(" ", Enumerable.Repeat(value, 23)) + $"\n23 {(Cases[index].Declaration.Contains("gets++") ? 23 : 0)}\n";
        Assert.Equal(Expected(i, 3) + Expected(j, 7) + "undefined undefined 2\n", run.StandardOutput);
    }
}
