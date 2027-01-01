using System.Diagnostics;
using Caldril.Backend.Emission;
using Caldril.TypeScript.Frontend;
using Caldril.Modules;
using Caldril.Tests;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: VM-CAP-007(1), TS-ISOLATE-003(1), TS-ISOLATE-009(3)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IsolateTakesOnlyTheGrantedRights(bool spawn)
    {
        const string source = """
            let count = 3;
            const result = runIsolated(() => request("size") + ":" + count, {
                onRequest: key => { count = 9; return key; }
            });
            console.log(result, count);
            console.log(runIsolated(async () => "sent " + await Promise.resolve("home")));
            // spec: TS-ISOLATE-011(2)
            class Detailed extends Error { status = 7; }
            function fail(): string { throw new Detailed("failed"); }
            try { runIsolated(() => fail()); } catch (e) {
                if (e instanceof Error) console.log(e.message, e.name, e instanceof Detailed);
            }
            """;
        await WithGrant(source, "spawn", spawn, "size:3 9\nsent home\nfailed Error false\n");
    }

    // spec: TS-TIMER-001(5), TS-TIMER-001(13), TS-TIMER-001(15)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TimersRequireTheClock(bool clock)
    {
        const string source = """
            let count = 3;
            const timer = setTimeout((value: number) => console.log(value, count), 0, count);
            count++;
            const late = setTimeout(() => console.log("cancelled"), 30);
            clearInterval(late);
            Promise.resolve().then(() => console.log("job"));
            console.log(typeof timer);
            """;
        await WithGrant(source, "clock", clock, "number\njob\n3 4\n");
    }

    private static async Task WithGrant(string source, string service, bool allow, string expected)
    {
        var directory = Path.Combine(Root, "bin", "std");
        var runTool = VmTools.Find(Root, VmTools.Names[0]);
        Assert.NotNull(runTool);
        var program = HilCompiler.Compile("main.ts", [new("main.ts", source)], HilTests.Library.Value);
        var (typed, reasons) = ProgramLowering.Lower(program, "main.ts", TypeScriptLibrary.Load(Path.Combine(directory, RuntimeName)));
        Assert.Empty(reasons);
        var module = Path.Combine(Path.GetTempPath(), $"hil-{Guid.NewGuid():N}.rmod");
        try
        {
            File.WriteAllBytes(module, ModuleContentDigest.Serialize(ModuleEmitter.Emit(typed!)));
            var start = new ProcessStartInfo(runTool, [module, "--allow", "console"])
                { RedirectStandardOutput = true, RedirectStandardError = true };
            if (allow)
            {
                start.ArgumentList.Add("--allow");
                start.ArgumentList.Add(service);
            }
            using var run = Process.Start(start)!;
            var token = TestContext.Current.CancellationToken;
            var output = run.StandardOutput.ReadToEndAsync(token);
            var errors = run.StandardError.ReadToEndAsync(token);
            await run.WaitForExitAsync(token);
            if (allow)
            {
                Assert.Equal("", await errors);
                Assert.Equal(0, run.ExitCode);
                Assert.Equal(expected, (await output).ReplaceLineEndings("\n"));
            }
            else
            {
                Assert.Contains("GrantMissing", await errors, StringComparison.Ordinal);
                Assert.NotEqual(0, run.ExitCode);
                Assert.Equal("", await output);
            }
        }
        finally { File.Delete(module); }
    }
}
