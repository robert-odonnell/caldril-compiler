using Caldril.Hosting;

namespace Caldril.TypeScript.Frontend.Tests;

// A union of a library's native handle and a library's class, seen from another project
// (profile sections 8.7 and 8.9).
public sealed partial class NativeLibraryTests
{
    private const string Values = """
        /** @library kit.host */
        export interface H { readonly [name: string]: number | undefined; }
        /** @library kit.host */
        export declare const H: { make(): H; print(text: string): void; };
        export class C { constructor(readonly size: number = 1) {} area(): number { return this.size * this.size; } }
        export class Box<T> { constructor(readonly held: T) {} }
        export function describe(value: H | C): string { return value instanceof C ? `C ${value.area()}` : `H ${value.width ?? 0}`; }
        export function pick(handle: boolean): H | C { return handle ? H.make() : new C(3); }
        export function boxed(value: H | Box<number>): number { return value instanceof Box ? value.held : value.width ?? 0; }
        export class Base {
            readonly seen: string;
            constructor(given?: H | C) { this.seen = given === undefined ? "none" : describe(given); }
            take(value: H | C): string { return "base " + describe(value); }
            give(handle: boolean): H | C { return pick(handle); }
        }
        """;

    // spec: CMP-SOURCE-005(6), CMP-NATIVE-001(1)
    [Fact]
    public async Task AProgramTellsALibrarysHandleFromItsClass()
    {
        var kit = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Kit", [], ("k.ts", Values));
        var lines = new List<string>();
        using var machine = await LoadAsync([kit], """
            import { Base, Box, C, H, boxed, describe, pick } from "Kit/k.ts";
            class D extends Base {
                override take(value: H | C): string { return "app " + (value instanceof C ? value.size : value.width ?? 0) + " " + super.take(value); }
            }
            class Plain extends Base {}
            class Big extends C { constructor() { super(5); } override area(): number { return 100; } }
            const tell = (value: H | C | undefined): string =>
                value === undefined ? "absent" : value instanceof Big ? "Big" : value instanceof C ? `C${value.size}` : `H${value.width ?? 0}`;
            H.print([new D().seen, new Plain(new C(2)).seen, new D(H.make()).seen, new Plain(new Big()).seen].join());
            H.print([describe(new C(4)), describe(H.make()), describe(new Big())].join());
            H.print([tell(pick(true)), tell(pick(false)), tell(new Big()), tell(undefined)].join());
            const base: Base = new D();
            H.print([base.take(new C(6)), base.take(base.give(true)), tell(base.give(false))].join());
            const either: H | Box<number> = new Box(8);
            H.print([boxed(either), boxed(H.make())].join());
            class Own { constructor(readonly text: string) {} }
            const three = (value: H | C | Own): string => value instanceof Own ? value.text : describe(value);
            H.print([three(new Own("own")), three(new C(2)), three(H.make())].join());
            """, machine =>
        {
            var host = new RillNativeLibrary("kit.host", 1);
            host.Interface("H")
                .Method("H.make", call => call.Return(call.NewHost(call.ResultType, 7)))
                .Method("H.print", call => lines.Add(call.ReadString(call.Argument(0))!))
                .Method("H.get", call => call.Return(call.ReadString(call.Argument(1)) == "width" ? call.Box(call.ResultType, RillValue.FromDouble(9)) : RillValue.FromInt32(0)));
            machine.RegisterNatives(host, 0);
        });
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal([
            "none,C 4,H 9,C 100",
            "C 16,H 9,C 100",
            "H9,C3,Big,absent",
            "app 6 base C 36,app 9 base H 9,C3",
            "8,9",
            "own,C 4,H 9",
        ], lines);
    }
}
