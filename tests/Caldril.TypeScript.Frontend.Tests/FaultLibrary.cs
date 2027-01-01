namespace Caldril.TypeScript.Frontend.Tests;

// A TypeScript library whose fail() throws an error code that is no TypeScript error: the VM
// refuses to write a lone UTF-16 surrogate (INTRINSIC-010(4)). No catch of a program sees it.
// spec: TypeScript profile section 5, Task faults
internal static class FaultLibrary
{
    internal const string Trap = "InvalidArray";

    private static readonly Lazy<Task<TypeScriptLibrary>> Built = new(static () => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Faults", [], ("faults.ts", """
        /** @intrinsic string_unit_slice */
        declare function units(s: string, from: number, to: number): string;
        /** @intrinsic render_value */
        declare function render(value: unknown, names: unknown, gap: string, style: number, level: number): unknown;
        export function fail(): number {
            render(units("😀", 0, 1), null, "", 0, 0);
            return 0;
        }
        """)));

    internal static Task<TypeScriptLibrary> GetAsync() => Built.Value;

    // The function at the top of the report's stack.
    internal static string RaiseSite(ToolRun run) =>
        run.StandardError.Split('\n').First(static line => line.StartsWith("  at ", StringComparison.Ordinal))[5..].Split(' ')[0].Trim();
}
