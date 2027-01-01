namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-IR-004(3)
    [Fact]
    public async Task GenericFilterUsesItsOpenElement()
    {
        await CheckLayouts("""
            export function present<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); }
            """, """
            import { present } from "Parts/lib";
            console.log(present([1, undefined, 2]).join());
            """, "1,2\n");
    }

    // spec: TS-LINK-001(5)
    [Fact]
    public async Task LinkedOptionalFieldRetainsItsDeclaredType()
    {
        await CheckLayouts("""
            export interface Item { n?: number; }
            export class Box implements Item { n?: number = 4; }
            """, """
            import { Box, type Item } from "Parts/lib";
            const item: Item = new Box();
            console.log(item.n);
            """, "4\n");
    }

    // spec: TS-VALUE-011(21)
    [Fact]
    public async Task LinkedNeverHasNoReturnSlot()
    {
        await CheckLayouts("""
            export function stop(): never { throw new Error("stop"); }
            """, """
            import { stop } from "Parts/lib";
            try { stop(); } catch { console.log("caught"); }
            """, "caught\n");
    }

    // spec: TS-GENERIC-006(17), CMP-IR-004(3)
    [Fact]
    public async Task LinkedReduceOverLength()
    {
        await CheckLayouts("""
            export function total<T extends { length: number }>(xs: readonly T[]): number {
                return xs.reduce((n, x) => n + x.length, 0);
            }
            """, """
            import { total } from "Parts/lib";
            console.log(total(["a", "bc"]), total([[1], [2, 3]]));
            """, "3 3\n");
    }

    // spec: CMP-IR-004(3)
    [Fact]
    public async Task LinkedArrayInClosedCallback()
    {
        await CheckLayouts("""
            function one<T>(item: T): number { return [item].length; }
            export function sizes<T>(xs: T[]): number[] {
                return xs.map(x => [x].length + one(x));
            }
            """, """
            import { sizes } from "Parts/lib";
            console.log(sizes([1, 2]).join(), sizes(["a"]).join());
            """, "2,2 2\n");
    }
}
