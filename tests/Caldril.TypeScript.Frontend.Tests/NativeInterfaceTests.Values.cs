using Caldril.Hosting;

namespace Caldril.TypeScript.Frontend.Tests;

// Native handles as ordinary values: by the host's identity as a Map key and
// a Set element, and beside other types in a union.
public sealed partial class NativeInterfaceTests
{
    private const string Parts = """
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export interface IPart { readonly id: string; name: string; }
        /** @library sample.run
         * @grants run log
         * @namespace Sample */
        export interface IRun {
            readonly first: IPart;
            readonly second: IPart;
            note(text: string): void;
        }

        """;

    // Each read of a property returns the host's object again, never the same guest value.
    [Fact]
    public async Task HandlesOfTwoLibrariesAreKeysByTheHostsIdentity()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Parts + Open + """
            const run = open();
            const counts = new Map<IPart, number>([[run.first, 1]]);
            counts.set(run.first, 2);
            counts.set(run.second, 3);
            run.note(`${counts.size} ${counts.get(run.first)} ${counts.has(run.second)}`);
            counts.delete(run.first);
            for (const [part, count] of counts) run.note(`${part.id} ${count}`);
            const parts = new Set<IPart | undefined>([run.first, run.second, run.first, undefined]);
            run.note(`${parts.size} ${parts.has(run.second)} ${parts.has(undefined)}`);
            const runs = new Map<IRun, Set<IPart>>([[run, new Set([run.second])]]);
            run.note(`${runs.get(run)?.has(run.second)} ${runs.get(run)?.has(run.first)}`);
            function distinct<T>(values: readonly T[]): number { return new Set(values).size; }
            run.note(`${distinct([run.first, run.first, run.second])} ${distinct([run, run])}`);
            const mixed = new Map<IPart | string, number>([[run.first, 1], ["p1", 2]]);
            run.note(`${mixed.get(run.first)} ${mixed.get("p1")} ${mixed.get(run.second)}`);
            """, PartLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["2 2 true", "p2 3", "3 true true", "true false", "2 1", "1 2 undefined"], lines);
    }

    [Fact]
    public async Task AUnionTellsAHandleFromItsOtherMembers()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Parts + Open + """
            const run = open();
            class Local { readonly id: string = "local"; }
            function primitive(value: IPart | string | number | undefined): string {
                if (typeof value === "string") return "text " + value;
                if (value === undefined) return "none";
                return typeof value === "number" ? `${value + 1}` : value.id;
            }
            run.note([primitive(run.first), primitive("p1"), primitive(1), primitive(undefined)].join());
            function instance(value: IPart | Local): string { return (value instanceof Local ? "class " : "host ") + value.id; }
            run.note([instance(run.second), instance(new Local())].join());
            function shared(value: IPart | Local): string { return value.id; }
            run.note([shared(run.second), shared(new Local())].join());
            function list(value: IPart | readonly IPart[]): number { return Array.isArray(value) ? value.length : 1; }
            run.note(`${list(run.first)} ${list([run.first, run.second])}`);
            function call(value: IPart | (() => string)): string { return typeof value === "function" ? value() : value.id; }
            run.note([call(run.first), call(() => "called")].join());
            function same(left: IPart | string, right: IPart): boolean { return left === right; }
            run.note(`${same(run.first, run.first)} ${same(run.second, run.first)} ${same("p1", run.first)}`);
            function part(value: IPart | string): IPart { return value as IPart; }
            run.note(part(run.first).id);
            part("p1");
            """, PartLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal((RillExitStatus.Trapped, "TypeMismatch"), (exit.Status, exit.TrapName));
        Assert.Equal(["p1,text p1,2,none", "host p2,class local", "p2,local", "1 2", "p1,called", "true false false", "p1"], lines);
    }

    [Theory]
    [InlineData("function f(value: IPart | Local): void { [value.name] = ['x']; }")]
    public async Task APropertyIsOnlyAssignedThroughAUnion(string source) =>
        await Refused(Parts + "class Local { name = ''; }\n" + source, "Narrow the receiver before writing");

    private static (RillNativeLibrary Kernel, RillNativeLibrary Run) PartLibraries(List<string> lines)
    {
        var kernel = new RillNativeLibrary("sample.kernel", 2, "model");
        kernel.Interface("IPart", requiredRights: 1)
            .Method("IPart.id", call => call.Return(call.NewString($"p{call.HostId(call.Argument(0))}")));
        var run = new RillNativeLibrary("sample.run", 1, "run", "log");
        run.Interface("IRun", requiredRights: 1, create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IRun.first", call => call.Return(call.NewHostIn(call.ResultType, 0, 1)))
            .Method("IRun.second", call => call.Return(call.NewHostIn(call.ResultType, 0, 2)))
            .Method("IRun.note", call => lines.Add(call.ReadString(call.Argument(1))!), requiredRights: 2);
        return (kernel, run);
    }
}
