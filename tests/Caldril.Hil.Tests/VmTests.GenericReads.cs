namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private const string First = """
        export function first<T>(items: readonly T[]): T {
            const value = items.at(0);
            if (value === undefined) throw new Error("missing");
            return value;
        }
        """;

    // spec: INTRINSIC-CORE-003(1,3), TS-LINK-007(3)
    [Fact]
    public async Task GenericReadKeepsScalarAndUnionValues()
    {
        await CheckLayouts(First + """

            export function read<T>(items: readonly T[]): T { return first(items); }
            export function local(): number | string {
                const a: (number | string)[] = [42];
                return first(a);
            }
            """, """
            import { first, read, local } from 'Parts/lib';
            enum Choice { A = 1, B = 2 }
            const choices: Choice[] = [Choice.B];
            const a: (number | string)[] = [42];
            const b: (number | string)[] = ["ok"];
            console.log(local(), first(a), read(a), read(b), first(choices) === Choice.B);
            console.log(first([1.25]), first([false]), first(["text"]), first([17n]) === 17n);
            """, "42 42 42 ok true\n1.25 false text true\n");
    }

    // spec: CMP-HIL-005(2,6), INTRINSIC-CORE-003(1,2)
    [Fact]
    public async Task GenericReadKeepsReferenceIdentity()
    {
        await CheckLayouts(First + """

            export class Box<T> {
                constructor(public value: T) {}
                get(): T { return this.value; }
                set(v: T) { this.value = v; }
            }
            export function append<T>(items: T[], x: T): T {
                items.push(x);
                return first(items);
            }
            """, """
            import { first, append, Box } from 'Parts/lib';
            class Item { n = 1; }
            interface Row { n: number; }
            const item = new Item();
            const literal = { n: 2 };
            const rows: Row[] = [literal];
            const array = [3];
            console.log(first([item]) === item, first([literal]) === literal,
                first(rows) === literal, first([array]) === array);
            const a: (number | string)[] = [];
            const box = new Box<number | string>("old");
            box.set(append(a, 42));
            console.log(box.get(), a.at(0));
            """, "true true true true\n42 42\n");
    }

    // spec: TS-ARRAY-003, INTRINSIC-CORE-003(1)
    [Fact]
    public async Task GenericReadDistinguishesNullAndUndefined()
    {
        await CheckLayouts(First + """

            export function pass<T>(value: T): T | undefined { return value; }
            export function maybe<T>(items: readonly T[]): T | undefined { return items.at(0); }
            """, """
            import { first, maybe, pass } from 'Parts/lib';
            const nullable: (number | null)[] = [null];
            const optional: (string | undefined)[] = [undefined];
            console.log(first(nullable) === null, maybe(optional) === undefined);
            console.log(pass<string | undefined>(optional[0]) === undefined);
            try { first(optional); } catch { console.log("missing"); }
            optional[0] = "here";
            console.log(first(optional));
            """, "true true\ntrue\nmissing\nhere\n");
    }

    // spec: TS-LINK-007(3), INTRINSIC-CORE-003(1)
    [Fact]
    public async Task GenericReadInPublishingProject()
    {
        await CheckLayouts(First + """

            class Item { n = 1; }
            interface Row { n: number; }
            enum Choice { A = 1, B = 2 }
            export function run() {
                const choices: Choice[] = [Choice.B];
                const item = new Item();
                const literal = { n: 2 };
                const rows: Row[] = [literal];
                const array = [3];
                const optional: (string | undefined)[] = ["ok"];
                const nullable: (number | null)[] = [null];
                console.log(first([item]) === item, first([literal]) === literal,
                    first(rows) === literal, first([array]) === array);
                console.log(first([1.25]), first([false]), first(["text"]), first([17n]) === 17n);
                console.log(first(optional), first(nullable) === null, first(choices) === Choice.B);
            }
            """, """
            import { run } from 'Parts/lib';
            run();
            """, "true true true true\n1.25 false text true\nok true true\n");
    }

    // spec: TS-LINK-007(3)
    [Fact]
    public async Task GenericReadForwardsTheBinderToAnotherModule()
    {
        await CheckLayouts("""
            import { first } from 'Base/lib';
            export function read<T>(items: readonly T[]): T { return first(items); }
            """, """
            import { read } from 'Parts/lib';
            const a: (number | string)[] = [42];
            console.log(read(a), read([1.25]));
            """, "42 1.25\n", dependency: First);
    }

    // spec: INTRINSIC-CORE-003(1). Values from erased inputs are checked
    // against the actual use in the linked generic body and its caller.
    [Theory]
    [InlineData("null")]
    [InlineData("'wrong'")]
    public async Task GenericReadRejectsAnInvalidNumber(string value)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export function checked<T>(value: T | undefined): T {
                if (value === undefined) throw new Error("missing");
                return value;
            }
            """)], null, [])));
        var app = ImageOf(AtLevel(2, $$"""
            import { checked } from "Parts/lib";
            const raw: unknown = {{value}};
            console.log(checked<number>(raw as number) + 1);
            """, false, parts));
        await CheckLinkedOutput(app, "", expectedTrap: "trap TypeMismatch");
    }
}
