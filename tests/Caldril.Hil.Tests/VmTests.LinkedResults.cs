namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-LINK-007(3), TS-ASYNC-009(5)
    [Fact]
    public async Task LinkedGenericResultUsesPublishedSlots()
    {
        await CheckLayouts("""
            export async function get<T>(v: T) { return { v, n: 1 }; }
            function make<T>(v: T) { return { v, n: 1 }; }
            export const made = make(8);
            """, """
            import { get, made } from "Parts/lib";
            console.log((await get(4)).v + 1, made.v + 1);
            """, "5 9\n");
    }

    // spec: TS-LINK-001(6)
    [Fact]
    public async Task LinkedUnionUsesTheSelectedClass()
    {
        await CheckLayouts("""
            export class A { x = 4; get g() { return this.x; } m() { return this.x; } }
            """, """
            import { A } from "Parts/lib";
            class B { x = "a"; get g() { return this.x; } m() { return this.x; } }
            function show(v: A | B) { const { x } = v; console.log(x, v.g, v.m()); }
            show(new A());
            show(new B());
            """, "4 4 4\na a a\n");
    }
}
