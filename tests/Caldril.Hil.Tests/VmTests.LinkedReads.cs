namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-LINK-023(9)
    [Fact]
    public async Task LinkedBoundChoice()
    {
        await CheckLayouts("""
            export interface Choice { choose<T>(a: T, b: T): T; }
            class Pick implements Choice {
                last = true;
                choose<T>(a: T, b: T): T { return this.last ? b : a; }
            }
            export function pick(): Choice { return new Pick(); }
            """, """
            import { pick, type Choice } from "Parts/lib";
            const c = pick();
            console.log(c.choose(1, 2), c.choose("a", "b"));
            class First implements Choice { choose<T>(a: T, b: T): T { return a; } }
            const first: Choice = new First();
            console.log(first.choose(3, 4));
            """, "2 b\n3\n");
    }

    // spec: TS-LINK-001(6)
    [Fact]
    public async Task LinkedRecordOrLocalDefault()
    {
        await CheckLayouts("""
            export function find(have: boolean) { return have ? { k: "a", v: 3 } : undefined; }
            """, """
            import { find } from "Parts/lib";
            for (const b of [true, false]) {
                const { k, v = -1 } = find(b) ?? { k: "b" };
                console.log(k, v);
            }
            """, "a 3\nb -1\n");
    }

    // spec: TS-LINK-001(5), TS-FUNCTION-009(13)
    [Fact]
    public async Task LinkedDefaultParameterOnMethod()
    {
        await CheckLayouts("""
            export interface Offset { add(n: number, by?: number): number; }
            class Plus implements Offset { add(n: number, by = 1) { return n + by; } }
            export function plus(): Offset { return new Plus(); }
            """, """
            import { plus } from "Parts/lib";
            console.log(plus().add(5));
            """, "6\n");
    }

    // spec: VM-LAYOUT-011(5)
    [Fact]
    public async Task LinkedArrayConstraint()
    {
        await CheckLayouts("""
            export function count<T extends readonly unknown[]>(values: T) { return values.length; }
            """, """
            import { count } from "Parts/lib";
            console.log(count([1, 2]));
            """, "2\n");
    }

    // spec: TS-LINK-001(6)
    [Fact]
    public async Task LinkedExtraKey()
    {
        await CheckLayouts("""
            export function value(): unknown { return { n: 8 }; }
            """, """
            import { value } from "Parts/lib";
            const x = value();
            if (typeof x === "object" && x !== null && "n" in x) console.log(x.n);
            """, "8\n");
    }

    // spec: TS-LINK-023(9)
    [Fact]
    public async Task LinkedLocalChoice()
    {
        await CheckLayouts("""
            export interface Choice { choose<T>(a: T, b: T): T; }
            """, """
            import type { Choice } from "Parts/lib";
            class First implements Choice {
                choose<T>(a: T, b: T): T { return a; }
            }
            const choice: Choice = new First();
            console.log(choice.choose(3, 4));
            """, "3\n");
    }

    // spec: TS-LINK-001(5)
    [Fact]
    public async Task LinkedSelfNamespace()
    {
        await CheckLayouts("""
            import * as me from "./lib.ts";
            export * as self from "./lib.ts";
            export const a = 1;
            export function mine(): object { return me; }
            """, """
            import { mine } from "Parts/lib";
            console.log(mine() === mine());
            """, "true\n");
    }
}
