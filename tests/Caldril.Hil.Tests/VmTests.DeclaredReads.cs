namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: TS-MODULE-014(10), TS-CLASS-015(2), TS-LINK-001(5)
    [Fact]
    public async Task DeclaredConstructionSharesTheEntryAndKeepsFieldsFresh()
    {
        await CheckLayouts("""
            export const start = 2;
            export const next = read();
            export function read() { return start + 10; }
            export class Pair {
                values: number[] = [];
                constructor(public x: number) { this.values.push(x); }
            }
            export const pair = new Pair(next);
            """, """
            import { start, next, read, pair, Pair } from 'Parts/lib';
            const other = new Pair(7);
            console.log(start, next, read(), pair.x, pair.values.join(), other.values.join());
            """, "2 12 12 12 12 7\n", checkLibrary: image =>
                Assert.DoesNotContain(image.Functions, f => f.Identity.Name == "<>initialize:Pair.new"));
    }

    // spec: TS-ASSIGN-011(9), TS-VALUE-002(26)
    [Fact]
    public async Task DeclaredOptionalReadKeepsPresence()
    {
        await CheckLayouts("""
            export interface Options { cause?: unknown }
            export function reason(options?: Options): unknown {
                if (options !== undefined && "cause" in options) return options.cause;
                return "missing";
            }
            """, """
            import { reason } from 'Parts/lib';
            console.log(reason(), reason({}), reason({ cause: undefined }), reason({ cause: 4 }));
            """, "missing missing undefined 4\n");
    }
}
