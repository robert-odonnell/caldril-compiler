using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// The members of a native interface beside its methods: properties and the
// index signature, each the host's accessor method.
public sealed partial class NativeInterfaceTests
{
    private const string Members = """
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export interface IPart {
            readonly id: string;
            name: string;
            count: number;
            get parent(): IPart;
            get hidden(): boolean;
            set hidden(value: boolean);
        }
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export interface Arguments { readonly [name: string]: number | undefined; }
        /** @library sample.kernel
         * @version 2
         * @grants model
         * @namespace Sample */
        export interface Names { readonly [index: number]: string; }
        /** @library sample.run
         * @grants run log
         * @namespace Sample */
        export interface IRun {
            readonly part: IPart;
            readonly args: Arguments;
            readonly names: Names;
            note(text: string): void;
        }

        """;

    // spec: CMP-NATIVE-001(2), CMP-NATIVE-001(4), CMP-NATIVE-002(1), CMP-NATIVE-002(2)
    [Fact]
    public async Task PropertiesAndAnIndexerAreTheHostsAccessorMethods()
    {
        var compiled = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, Members + """
            export function use(run: IRun): void {
                const part = run.part;
                run.note(part.id);
                part.name = part.name;
                part.count = part.count;
                part.parent.hidden = part.hidden;
                const w = run.args["w"];
                run.note(run.names[0]);
            }
            """);
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        var expected = Natives(CaldrilPrograms.Read("NativeMembers"));
        Assert.Equal(14, expected.Length);
        Assert.Equal(expected, Natives(compiled.Image!));
    }

    [Fact]
    public async Task AProgramReadsAndWritesTheHostsProperties()
    {
        var lines = new List<string>();
        using var machine = await LoadAsync(Members + Open + """
            const run = open();
            const part = run.part;
            run.note(part.id);
            part.name = "lid";
            part.name += "!";
            part.count++;
            part.count *= 4;
            const written = (part.count -= 1);
            run.note(`${part.name} ${part.count} ${written} ${part.hidden}`);
            [part.count, part.hidden] = [5, true];
            const { part: { parent: { name, count: total, hidden } } } = run;
            run.note(`${name} ${total} ${hidden}`);
            let text = "";
            ({ id: text } = part);
            run.note(text);
            function counted(): IPart { run.note("once"); return part; }
            counted().count += 1;
            const none: IPart | undefined = part.count > 100 ? part : undefined;
            run.note(`${none?.name ?? "none"} ${part.count}`);
            const args = run.args;
            const key = "wi" + "dth";
            run.note(`${args[key] ?? -1} ${args["height"] ?? -1} ${args.width ?? -1}`);
            const { width = 9, height = 8 } = args;
            run.note(`${width} ${height}`);
            if (args["width"] !== undefined) run.note(`${args["width"] + 1}`);
            const maybe: Arguments | undefined = part.count > 0 ? args : undefined;
            run.note(`${maybe?.width ?? 0} ${maybe?.["height"] ?? 0} ${run.names[2]}`);
            """, MemberLibraries(lines), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.True(exit.Status == RillExitStatus.Returned, exit.Report);
        Assert.Equal(["p1", "lid! 11 11 false", "lid! 5 true", "p1", "once", "none 6", "3 -1 3", "3 8", "4", "3 0 n2"], lines);
    }

    [Theory]
    [InlineData("/** @library a */ export interface A { readonly id: string; }\nfunction f(a: A): void { a.id = 'x'; }", null)]
    [InlineData("/** @library a */ export interface A { get id(): string; }\nfunction f(a: A): void { a.id = 'x'; }", null)]
    [InlineData("/** @library a */ export interface A { id?: string; }", "The native property 'A.id' cannot be optional")]
    [InlineData("/** @library a */ export interface A { set id(value: string); }", "has a setter and no getter")]
    [InlineData("/** @library a */ export interface A { get id(): string; set id(value: string | number); }", "must take the type its getter returns")]
    [InlineData("/** @library a */ export interface A { readonly id: Map<string, number>; }", "The native property 'A.id' does not cross to the host: 'Map<string, number>' has no form for the host.")]
    [InlineData("/** @library a */ export interface A { 'an id': string; }", "must have an ordinary name")]
    [InlineData("/** @library a */ export interface A { readonly [key: string]: number; readonly id: number; }", "it cannot have another member")]
    [InlineData("/** @library a */ export interface A { readonly [key: string]: Map<string, number>; }", "An index signature of the native interface 'A' does not cross to the host")]
    [InlineData("/** @library a */ export interface A { readonly id: string; }\nfunction f(a: A): string { return a['id']; }", "is read by its name")]
    [InlineData("/** @library a */ export interface A { readonly id: string; }\nfunction f(a: A) { const { id, ...rest } = a; return rest; }", "it has no rest")]
    [InlineData("/** @library a */ export interface A { readonly id: string; }\nfunction f(a: A) { return { ...a }; }", "no fields to spread")]
    [InlineData("/** @library a */ export interface A { readonly id: string; }\nconst a: A = { id: 'x' };", "Only the host makes a value of a native interface")]
    [InlineData("/** @library a */ export interface A { readonly [key: number]: number; }\nconst a: A = { 1: 1 };", "Only the host makes a value of a native interface")]
    [InlineData("/** @library a */ export interface A { readonly [key: string]: number; }\nfunction f(a: A) { return Object.keys(a); }", null)]
    [InlineData("/** @library a */ export interface A { readonly [key: string]: number; }\nfunction f(a: A) { for (const k in a) console.log(k); }", null)]
    [InlineData("/** @library a */ export interface A { readonly [key: string]: number; }\nfunction f(a: A): boolean { return 'x' in a; }", "no fields to test for")]
    public async Task AMemberTheHostCannotServeIsRefused(string source, string? message) => await Refused(source, message);

    // An index signature without undefined promises a value for every key.
    [Fact]
    public async Task AKeyWithoutAValueTrapsWhereOneIsPromised()
    {
        using var machine = await LoadAsync(Members + Open + "open().note(open().names[-1]);", MemberLibraries([]), run: 3);
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal((RillExitStatus.Trapped, "NullDeref"), (exit.Status, exit.TrapName));
        Assert.Contains("The native method 'Names.get' returned no value.", exit.Report, StringComparison.Ordinal);
    }

    private static (RillNativeLibrary Kernel, RillNativeLibrary Run) MemberLibraries(List<string> lines)
    {
        var (name, count, hidden) = ("", 2.0, false);
        var kernel = new RillNativeLibrary("sample.kernel", 2, "model");
        kernel.Interface("IPart", requiredRights: 1)
            .Method("IPart.id", call => call.Return(call.NewString("p1")))
            .Method("IPart.name", call => call.Return(call.NewString(name)))
            .Method("IPart.set:name", call => name = call.ReadString(call.Argument(1))!)
            .Method("IPart.count", call => call.Return(RillValue.FromDouble(count)))
            .Method("IPart.set:count", call => count = call.Argument(1).AsDouble())
            .Method("IPart.parent", call => call.Return(call.Argument(0)))
            .Method("IPart.hidden", call => call.Return(RillValue.FromBoolean(hidden)))
            .Method("IPart.set:hidden", call => hidden = call.Argument(1).AsBoolean());
        kernel.Interface("Arguments", requiredRights: 1)
            .Method("Arguments.get", call => call.Return(call.ReadString(call.Argument(1)) == "width" ? call.Box(call.ResultType, RillValue.FromDouble(3)) : RillValue.FromInt32(0)));
        kernel.Interface("Names", requiredRights: 1)
            .Method("Names.get", call => call.Return(call.Argument(1).AsDouble() < 0 ? RillValue.FromInt32(0) : call.NewString($"n{call.Argument(1).AsDouble()}")));
        var run = new RillNativeLibrary("sample.run", 1, "run", "log");
        run.Interface("IRun", requiredRights: 1, create: call => call.Return(call.NewHost(call.ResultType, 1)))
            .Method("IRun.part", call => call.Return(call.NewHostIn(call.ResultType, 0, 7)))
            .Method("IRun.args", call => call.Return(call.NewHostIn(call.ResultType, 0, 8)))
            .Method("IRun.names", call => call.Return(call.NewHostIn(call.ResultType, 0, 9)))
            .Method("IRun.note", call => lines.Add(call.ReadString(call.Argument(1))!), requiredRights: 2);
        return (kernel, run);
    }
}
