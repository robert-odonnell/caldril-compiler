namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-LINK-007(3), INTRINSIC-CORE-003(1)
    [Fact]
    public async Task GenericComparisonOfIndexedValues()
    {
        await CheckLayouts("""
            export function itemAt<T>(items: readonly T[], index: number): T {
                const item = items[index];
                if (item === undefined) throw new Error("missing");
                return item;
            }
            export function local(): void {
                const a: (string | number)[] = [42];
                console.log(itemAt(a, 0), itemAt([false], 0), itemAt([0], 0));
            }
            """, """
            import { itemAt, local } from 'Parts/lib';
            local();
            const items: (string | null | undefined)[] = [undefined, null, ""];
            try { itemAt(items, 0); } catch { console.log("missing"); }
            console.log(itemAt(items, 1) === null, itemAt(items, 2) === "");
            """, "42 false 0\nmissing\ntrue true\n");
    }

    // spec: CMP-HIL-011(4), INTRINSIC-CORE-003(1)
    [Fact]
    public async Task GenericComparisonOfAbsentAndFalsyValues()
    {
        await CheckLayouts("""
            export function check<T>(x: T): void {
                console.log(x === undefined, undefined !== x, null === x, x !== null, x == null, null != x);
                console.log(!Boolean(x), Boolean(x) ? 1 : 0, typeof x, typeof x === "undefined", "number" === typeof x);
            }
            """, """
            import { check } from 'Parts/lib';
            check<number | undefined>(undefined);
            check<string | null>(null);
            check(0);
            check(NaN);
            check(false);
            check("");
            check("ok");
            """, "true false false true true false\ntrue 0 undefined true false\n" +
                "false true true false true false\ntrue 0 object false false\n" +
                "false true false true false true\ntrue 0 number false true\n" +
                "false true false true false true\ntrue 0 number false true\n" +
                "false true false true false true\ntrue 0 boolean false false\n" +
                "false true false true false true\ntrue 0 string false false\n" +
                "false true false true false true\nfalse 1 string false false\n");
    }

    // spec: TS-LINK-007(3), INTRINSIC-CORE-003(1)
    [Fact]
    public async Task GenericComparisonOfDifferentRepresentations()
    {
        await CheckLayouts("""
            export function compare<T>(x: T, y: T, z: T | undefined, other: unknown): void {
                console.log(x === y, y !== x, x === z, z !== x, x !== other, other === x);
            }
            export function local(): void {
                compare<number | string>(0, -0, 0, "0");
                compare<number | string>(NaN, NaN, NaN, NaN);
                compare<number | string>("ab", "a" + "b", "ab", "ab");
            }
            """, """
            import { compare, local } from 'Parts/lib';
            local();
            class Item { n = 1; }
            const a = new Item();
            const b = new Item();
            compare(a, b, a, b);
            compare<number | undefined>(undefined, undefined, undefined, null);
            compare(NaN, NaN, NaN, NaN);
            """, "true false true false true false\nfalse true false true true false\n" +
                "true false true false false true\nfalse true true false true false\n" +
                "true false true false true false\nfalse true false true true false\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task GenericComparisonInClassAndSwitch()
    {
        await CheckLayouts("""
            export class Box<T> {
                constructor(public value: T) {}
                missing(): boolean { return undefined === this.value; }
                absent(): boolean { return null == this.value; }
                matches(n: number): boolean { return n === this.value && this.value === n; }
                same(x: T): boolean { return this.value === x; }
                tag(): string { return Boolean(this.value) ? typeof this.value : "empty"; }
            }
            export function pick<T>(x: T, y: T): string {
                switch (x) {
                    case undefined: return "missing";
                    case 0: return "zero";
                    case y: return "same";
                    default: return "other";
                }
            }
            export function literal<T>(x: T): boolean { return x === "ok" && 0 !== x; }
            """, """
            import { Box, pick, literal } from 'Parts/lib';
            const a = new Box<number | undefined>(undefined);
            const b = new Box<number | string>("ok");
            console.log(a.missing(), a.same(undefined), a.tag(), b.missing(), b.same("ok"), b.tag());
            const c = new Box<number | null>(null);
            const zero = new Box<number>(0);
            console.log(a.absent(), c.missing(), c.absent(), zero.absent(), zero.matches(-0), b.matches(0));
            console.log(pick<number | undefined>(undefined, 0), pick(-0, 1), pick("ab", "ab"), pick(false, true));
            console.log(literal("ok"), literal(0));
            """, "true true empty false true string\ntrue false true false true false\nmissing zero same other\ntrue false\n");
    }
}
