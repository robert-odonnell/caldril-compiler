namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-007(5), TS-LINK-007(3), TS-ARRAY-003
    [Fact]
    public async Task PublishedArrayHelpersKeepTheTemplateArguments()
    {
        await CheckLayouts("""
            export function required<T>(items: readonly T[], i: number): T {
                const value = items.at(i);
                if (value === undefined) throw new Error("missing");
                return value;
            }
            export function remove<A, B>(items: B[], first: A): B {
                const value = items.pop();
                if (value === undefined) throw new Error("empty");
                return value;
            }
            export function copy<T>(items: readonly T[]): T[] {
                const tail = items.slice(1);
                return tail.reverse();
            }
            export function position<T>(items: readonly T[], value: T): number {
                return items.indexOf(value);
            }
            """, """
            import { required, remove, position, copy } from 'Parts/lib';
            const a = [3, 4];
            console.log(copy([1, 2, 3]).join(","));
            console.log(required(a, -1), position(a, 3), remove(a, "x"), a.length);
            console.log(required(["ok"], 0), position(["ok"], "no"));
            try { required(a, 1); } catch { console.log("missing"); }
            """, "3,2\n4 0 4 1\nok -1\nmissing\n");
    }

    // spec: VM-LAYOUT-011(5), CMP-HIL-005(6)
    [Fact]
    public async Task GenericReadOfRecordArraySeesLaterWrites()
    {
        await CheckLayouts("""
            interface Row { n: number; flag?: boolean }
            interface Holder { readonly rows: readonly Row[] }
            function read<T>(items: readonly T[], alias: unknown, change: () => void): T {
                if (items !== alias) throw new Error("copied");
                change();
                const value = items.at(0);
                if (value === undefined) throw new Error("missing");
                return value;
            }
            export function run(): number {
                const rows: Row[] = [{ n: 1 }];
                const holder: Holder = { rows };
                const first = read(holder.rows, rows, () => {
                    if (rows.length > 0) rows[0] = { n: 5 };
                });
                first.n++;
                if (rows.length > 0) return rows[0].n;
                throw new Error("missing row");
            }
            """, """
            import { run } from 'Parts/lib';
            console.log(run());
            """, "6\n");
    }
}
