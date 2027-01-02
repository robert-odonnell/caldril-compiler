using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ProjectCapabilityTests
{
    // Profile §8.7. Metadata inspection stops before lowering. A class needs all
    // inherited slots even if its body is empty. A call needs one known receiver.
    [Fact]
    public async Task InspectionChecksInheritedSlotsAndSymbolKeysAtTheirUses()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("parts.ts", """
            export interface Point { x: number; }
            export class Root<T> { get(x: T | undefined): Point { return { x: 1 }; } }
            export class Base<T> extends Root<T[]> {}
            export const read = Symbol("read");
            export class Counter { [read](): number { return 1; } }
            export class Options { constructor(readonly n?: number, readonly active?: boolean) {} }
            export class Quantity { show(): string { return "q"; } }
            export class Measure extends Quantity {}
            export function quantity(): Quantity { return new Quantity(); }
            export class Length extends Quantity { label(): string { return "mm"; } }
            export class Angle extends Quantity { secret(): string { return "s"; } label(...n: number[]): string { return "turn" + n.length; } }
            """));
        const string imports = """
            import { Base, Counter, read, Options, Quantity, Measure, quantity, type Length, type Angle } from "Parts/parts.ts";

            """;
        const string invalid = imports + """
            const detached = new Counter()[1 < 2 ? read : read];
            class Local extends Quantity {}
            const list: Measure[] = [];
            list.push(quantity());
            const map = new Map<string, Local>();
            map.set("a", new Quantity());
            """;
        var project = new TypeScriptProject("App", [new("app.ts", invalid)], "app.ts", [library.Module])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        var result = TypeScriptCompiler.CompileProject(project, metadataOnly: true);
        Assert.Null(result.Image);
        foreach (var (site, reason) in new[]
        {
            ("quantity()", "The source type is 'Quantity' and the destination is 'Measure'."),
            ("new Quantity()", "The source type is 'Quantity' and the destination is 'Local'."),
        })
        {
            Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Message.StartsWith("Using a plain object as a class instance is not in Caldril at level 4.", StringComparison.Ordinal) &&
                d.Message.Contains(reason, StringComparison.Ordinal) && invalid.Substring(d.Span.Start, d.Span.Length) == site);
        }

        const string valid = imports + """
            class Deep extends Base<number> {}
            const deep = new Deep();
            class View extends Options {}
            const options: Options = new View(1, true);
            class Child extends Quantity {}
            function show(q: Length | Angle): string { return q.show(); }
            function label(q: Length | Angle): string { return q.label(); }
            const value = new Counter()[read]();
            const detached: () => number = new Counter()[read];
            const list: Quantity[] = [];
            list.push(new Measure());
            const map = new Map<string, Quantity>();
            map.set("a", new Child());
            """;
        var clean = TypeScriptCompiler.CompileProject(project with { Files = [new("app.ts", valid)] }, metadataOnly: true);
        Assert.False(clean.Diagnostics.HasErrors, TypeScriptProjects.Describe(clean));
        Assert.Null(clean.Image);
    }
}
