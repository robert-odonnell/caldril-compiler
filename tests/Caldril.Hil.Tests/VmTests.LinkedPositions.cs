namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-LINK-001(5)
    [Fact]
    public async Task LinkedCommonClassParameter()
    {
        await CheckLayouts("""
            export class Root { value() { return 0; } }
            export class A extends Root { override value() { return 1; } }
            export class B extends Root { override value() { return 2; } }
            export function read(x: A | B) { return x.value(); }
            """, """
            import { B, read } from "Parts/lib";
            console.log(read(new B()));
            """, "2\n");
    }

    // spec: TS-LINK-001(5)
    [Fact]
    public async Task LinkedTupleParameter()
    {
        await CheckLayouts("""
            export function format(x: [number, string]) { return x[1] + x[0]; }
            """, """
            import { format } from "Parts/lib";
            console.log(format([3, "a"]));
            """, "a3\n");
    }

    // spec: RMOD-IDENTITY-005(1)
    [Fact]
    public async Task LinkedPromiseMethodResult()
    {
        await CheckLayouts("""
            export interface Runner { run(): Promise<void>; }
            export class Job implements Runner { run(): Promise<void> { return Promise.resolve(); } }
            export function accept(task: Promise<void>) { return "ok"; }
            """, """
            import { Job, accept, type Runner } from "Parts/lib";
            const r: Runner = new Job();
            console.log(accept(r.run()));
            """, "ok\n");
    }

    // spec: TS-LINK-001(5)
    [Fact]
    public async Task LinkedCommonErrorParameter()
    {
        await CheckLayouts("""
            export class A extends Error { constructor() { super("a"); } }
            export class B extends Error { constructor() { super("b"); } }
            export function read(x: A | B) { return x.message; }
            """, """
            import { B, read } from "Parts/lib";
            console.log(read(new B()));
            """, "b\n");
    }

    // spec: TS-LINK-001(5), RMOD-IDENTITY-005(1)
    [Fact]
    public async Task LinkedCommonClassMethodResult()
    {
        await CheckLayouts("""
            export class Base { id() { return 0; } }
            export class A extends Base { override id() { return 1; } }
            export class B extends Base { override id() { return 2; } }
            export interface Source { get(): A | B; }
            export class Holder implements Source { get(): A | B { return new B(); } }
            """, """
            import { Holder, type Source } from "Parts/lib";
            const src: Source = new Holder();
            console.log(src.get().id());
            """, "2\n");
    }
}
