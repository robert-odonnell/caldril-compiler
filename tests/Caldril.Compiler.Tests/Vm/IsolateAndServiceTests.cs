using Caldril.Bytecode;
using Caldril.Compiler.Driver;
using Caldril.Modules;
using Caldril.Rmod;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;

namespace Caldril.Compiler.Tests.Vm;

public sealed class IsolateAndServiceTests
{
    // spec: VM-ISO-006(1), VM-ISO-006(2)
    [Fact]
    public async Task Stage6GenericIsolateJoinParksWhileAnotherFiberRuns()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-join", directory.Path);
        var image = ModuleReader.Read(await File.ReadAllBytesAsync(outputPath));
        var main = Assert.Single(
            image.Functions,
            static function => function.Identity.Name == "main");
        Assert.Contains(
            VmProgram.Decode(main.Body.Code),
            static instruction => instruction.OpCode == OpCode.IsolateSpawn);
        Assert.Contains(
            VmProgram.Decode(main.Body.Code),
            static instruction => instruction.OpCode == OpCode.CallIntrinsic &&
                instruction.A == (ushort)IntrinsicId.IsolateJoin);

        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.True(
            runTool.ExitCode == 42,
            $"Expected exit 42, found {runTool.ExitCode}." +
            $"{Environment.NewLine}stdout:{Environment.NewLine}{runTool.StandardOutput}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{runTool.StandardError}");
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // The joiner did not spawn the target: it is handed the target's handle by capture, which
    // re-mints the binding in the joiner's own authority table (VM-ISO-010(4)).
    // spec: VM-ISO-006(1), VM-ISO-006(2), VM-ISO-010(4)
    [Fact]
    public async Task Stage6IsolateCompletionWakesANonSpawningJoiner()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/cross-isolate-join", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(42, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-010(4), CONTRACT-DELEGATE-001(2)
    [Fact]
    public async Task Stage6IsolatePortsRouteOnlyThroughTheirOwningSchedulers()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-ports", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.True(
            runTool.ExitCode == 42,
            $"Expected exit 42, found {runTool.ExitCode}." +
            $"{Environment.NewLine}stdout:{Environment.NewLine}{runTool.StandardOutput}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{runTool.StandardError}");
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-007(1), VM-ISO-007(2), VM-ISO-007(4)
    [Fact]
    public async Task Stage6IsolateCancellationRunsCleanupBeforeJoinCompletes()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cancel", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.True(
            runTool.ExitCode == 42,
            $"Expected exit 42, found {runTool.ExitCode}." +
            $"{Environment.NewLine}stdout:{Environment.NewLine}{runTool.StandardOutput}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{runTool.StandardError}");
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // A fiber that never yields still has to be stoppable: the interpreter polls
    // the isolate's cancellation flag itself (VM-FIBER-010). Without that poll
    // the worker below spins forever and the join never returns.
    // spec: VM-ISO-007(1), VM-ISO-007(2), VM-ISO-007(4)
    [Fact]
    public async Task Stage6IsolateCancellationInterruptsABusyLoop()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cancel-busy-loop", directory.Path);

        // This proof specifically needs cancellation from another OS thread
        // while the interpreter is still inside the busy fiber.
        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath, grantDefaultServices: true, budgeted: false);
        Assert.True(
            runTool.ExitCode == 42,
            $"Expected exit 42, found {runTool.ExitCode}." +
            $"{Environment.NewLine}stdout:{Environment.NewLine}{runTool.StandardOutput}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{runTool.StandardError}");
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-007(2), VM-ISO-007(4)
    [Fact]
    public async Task Stage6IsolateCancellationResumesATimerInsideActiveCleanup()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cancel-active-cleanup", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(42, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-007(1), VM-ISO-007(4)
    [Fact]
    public async Task Stage6IsolateCancellationOverridesFinishedMainWhileFiberRemains()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cancel-after-main", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(42, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-007(3)
    [Fact]
    public async Task Stage6IsolateCancellationPreservesCleanupTrap()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cancel-trap", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        // spec: CONTRACT-HOST-015(2)
        // A cancellation whose cleanup traps is a trap exit.
        var streamPath = Path.Combine(directory.Path, "traps.jsonl");
        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath, "--traps-out", streamPath);
        Assert.Equal(1, runTool.ExitCode);
        Assert.Contains("AssertFail", runTool.StandardError, StringComparison.Ordinal);
        var records = (await File.ReadAllLinesAsync(streamPath))
            .Select(line => System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(line)).ToArray();
        Assert.Equal(2, records.Length);
        Assert.Equal(2, records[0].GetProperty("isolate").GetInt32());
        Assert.Equal("AssertFail", records[0].GetProperty("name").GetString());
        Assert.Equal(2, records[1].GetProperty("joined").GetInt32());
    }

    // spec: VM-ISO-007(2), VM-ISO-007(3)
    [Fact]
    public async Task Stage6IsolateCancellationFinishesSiblingCleanupBeforeReportingTrap()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cancel-sibling-cleanup", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(1, runTool.ExitCode);
        Assert.Equal("cleaned\n", runTool.StandardOutput);
        Assert.Contains("AssertFail", runTool.StandardError, StringComparison.Ordinal);
    }

    // Source cannot write an isolate's number as a handle (IsolateHandleProvenanceTests); the
    // invalid handle it can reach is one that was never assigned.
    // spec: VM-ISO-010(3)
    [Fact]
    public async Task Stage6IsolateCancellationRejectsUnknownHandle()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/invalid-isolate-cancel", directory.Path);
        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(1, runTool.ExitCode);
        Assert.Contains(
            "trap InvalidCapability: isolate cancel: value is not an isolate handle of this isolate",
            runTool.StandardError,
            StringComparison.Ordinal);
    }

    // spec: VM-ISO-006(1), VM-ISO-006(2)
    [Fact]
    public async Task Stage6NestedIsolateJoinWakesItsOwningScheduler()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/nested-isolate-join", directory.Path);
        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.True(
            runTool.ExitCode == 42,
            $"Expected exit 42, found {runTool.ExitCode}." +
            $"{Environment.NewLine}stdout:{Environment.NewLine}{runTool.StandardOutput}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{runTool.StandardError}");
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-002
    [Fact]
    public async Task Stage6GenericIsolateSpawnAcceptsExplicitEmptyBytes()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/prefixed-isolate-spawn", directory.Path);
        var image = ModuleReader.Read(await File.ReadAllBytesAsync(outputPath));
        var main = Assert.Single(
            image.Functions,
            static function => function.Identity.Name == "main");
        var instructions = VmProgram.Decode(main.Body.Code);
        Assert.Contains(
            instructions,
            static instruction => instruction.OpCode == OpCode.CallIntrinsic &&
                instruction.A == (ushort)IntrinsicId.ArrayNew);
        Assert.Contains(
            instructions,
            static instruction => instruction.OpCode == OpCode.IsolateSpawn);

        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(42, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-002(1), VM-ISO-002(2), VM-ISO-002(3)
    [Fact]
    public async Task Stage6IsolateSpawnTransfersCapturedCyclicObjectGraphs()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var outputPath = VmProgram.Publish("isolate/isolate-cyclic-capture", directory.Path);
        var disassembleTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-disassemble.exe"), outputPath);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), outputPath);
        Assert.Equal(42, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);
    }

    // spec: VM-ISO-002(7), CONTRACT-DELEGATE-001(1), VM-ISO-010(4)
    [Fact]
    public async Task CapturedMailboxCapabilityIsRemintedInTheChildAndCanDelegateBack()
    {
        var run = await VmProgram.RunAsync("isolate/mailbox-delegation");

        Assert.True(run.ExitCode == 42, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    // spec: VM-PORT-004(2)
    [Fact]
    public async Task MailboxRejectsSendsBeyondCapacityAndAfterClose()
    {
        var run = await VmProgram.RunAsync("isolate/mailbox-bounds");

        Assert.True(run.ExitCode == 42, run.StandardError);
    }

    // spec: CONTRACT-DELEGATE-001(2), CONTRACT-DELEGATE-001(3)
    [Theory]
    [InlineData("capture-without-delegate", "trap CapabilityWidening")]
    [InlineData("attenuate-wider", "trap CapabilityWidening")]
    [InlineData("delegated-receive", "trap InvalidCapability")]
    public async Task CapabilityMisuseTrapsWithANamedCode(
        string name,
        string expectedTrap)
    {
        var run = await VmProgram.RunAsync("isolate/" + name);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expectedTrap, run.StandardError, StringComparison.Ordinal);
    }

    // Manifests below are [n, (service, rights) * n, isolates, fibers, queue, requests];
    // services: console 1, fs 2, clock 3, spawn 5; rights: delegate 4,
    // invoke 16, read 32, write 64. caldril-run grants the root only what --allow
    // names, with every right that service carries, and delegate.
    // spec: VM-CAP-003, VM-CAP-004, VM-CAP-006, VM-CAP-007(2)
    [Theory]
    [InlineData("root-denied-console", "--allow fs --allow clock --allow args --allow spawn", "trap GrantMissing: grant lookup: isolate holds no console grant")]
    [InlineData("child-without-console", "", "grant lookup: isolate holds no console grant")]
    [InlineData("child-without-spawn", "", "isolate spawn: isolate holds no spawn grant")]
    [InlineData("root-denied-spawn", "--allow console --allow fs --allow clock --allow args", "trap GrantMissing: isolate spawn: isolate holds no spawn grant")]
    [InlineData("manifest-absent-grant", "--allow console --allow clock --allow args --allow spawn", "trap GrantMissing: isolate spawn: the spawner holds no fs grant")]
    [InlineData("manifest-without-delegate", "", "CapabilityWidening: vm.trap: isolate spawn: the spawner's console grant cannot be delegated")]
    [InlineData("manifest-wider-rights", "", "CapabilityWidening: vm.trap: isolate spawn: the console grant asks for rights the spawner lacks")]
    [InlineData("manifest-wider-budget", "--max-fibers 4", "trap CapabilityWidening: isolate spawn: the fiber budget exceeds the spawner's")]
    [InlineData("manifest-malformed", "", "trap InvalidCallArgs: isolate spawn: malformed grant manifest")]
    [InlineData("isolate-budget", "--max-isolates 1", "trap BudgetExhausted: isolate spawn: isolate budget exhausted")]
    [InlineData("fiber-budget", "", "BudgetExhausted: vm.trap: fiber spawn: live-fiber budget exhausted")]
    [InlineData("queue-budget", "", "BudgetExhausted: vm.trap: mailbox create: queue-capacity budget exhausted")]
    public async Task GrantAndBudgetViolationsTrapWithANamedCode(
        string name,
        string runArguments,
        string expectedTrap)
    {
        var run = await VmProgram.RunAsync("isolate/" + name, runArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expectedTrap, run.StandardError, StringComparison.Ordinal);
    }

    // The command-line host holds no authority until --allow names a service
    // (VM-CAP-001). The harness adds --allow all for every test
    // that is not about grants, so this one names its own to see the default.
    // spec: VM-CAP-001(1), VM-CAP-001(3)
    [Fact]
    public async Task TheCommandLineHostGrantsNothingWithoutAnAllow()
    {
        var denied = await VmProgram.RunAsync("isolate/no-allow", "--allow", "clock");
        Assert.NotEqual(0, denied.ExitCode);
        Assert.Empty(denied.StandardOutput);
        Assert.Contains(
            "trap GrantMissing: grant lookup: isolate holds no console grant",
            denied.StandardError,
            StringComparison.Ordinal);

        var named = await VmProgram.RunAsync("isolate/allow-console", "--allow", "console");
        Assert.True(named.ExitCode == 0, named.StandardError);
        Assert.Equal("reached the console\n", named.StandardOutput);

        var all = await VmProgram.RunAsync("isolate/allow-all", "--allow", "all");
        Assert.True(all.ExitCode == 0, all.StandardError);
        Assert.Equal("reached the console\n", all.StandardOutput);
    }

    // A service named alone carries every right it can hold; `service:right`
    // narrows the grant to the named rights, which the VM checks against each
    // operation's contract (VM-CAP-001).
    // spec: CONTRACT-SERVICE-003(1)
    [Fact]
    public async Task AnAllowCanNameTheRightsItGrants()
    {
        // Printing is a console `write` request, so a read-only console grant is refused when the
        // request is made (CONTRACT-SERVICE-003).
        var read = await VmProgram.RunAsync("isolate/allow-console-read", "--allow", "console:read");
        Assert.NotEqual(0, read.ExitCode);
        Assert.Empty(read.StandardOutput);
        Assert.Contains(
            "trap GrantMissing: service request: the console binding lacks the operation's right",
            read.StandardError,
            StringComparison.Ordinal);

        var write = await VmProgram.RunAsync("isolate/allow-console-write", "--allow", "console:write");
        Assert.True(write.ExitCode == 0, write.StandardError);
        Assert.Equal("reached the console\n", write.StandardOutput);

        var listed = await VmProgram.RunAsync("isolate/allow-console-list", "--allow", "console:read,write");
        Assert.True(listed.ExitCode == 0, listed.StandardError);
        Assert.Equal("reached the console\n", listed.StandardOutput);

        // Repeated allows accumulate rights on the one service.
        var repeated = await VmProgram.RunAsync("isolate/allow-console-twice", "--allow", "console:read", "--allow", "console:write");
        Assert.True(repeated.ExitCode == 0, repeated.StandardError);
        Assert.Equal("reached the console\n", repeated.StandardOutput);
    }

    // An --allow the host cannot honor is a usage error, not a silent partial
    // grant: naming rights a service does not carry is as wrong as naming a
    // service that does not exist.
    [Theory]
    [InlineData("clock:read", "error: the clock service carries no read right")]
    [InlineData("console:invoke", "error: the console service carries no invoke right")]
    [InlineData("console:bogus", "error: unknown right for --allow: bogus")]
    [InlineData("bogus:read", "error: unknown service for --allow: bogus")]
    [InlineData("console:", "error: missing right for --allow: console:")]
    [InlineData("console:read,", "error: missing right for --allow: console:read,")]
    [InlineData("all:read", "error: --allow all names every service and takes no rights")]
    public async Task AnAllowTheHostCannotHonorIsRejected(string value, string expectedError)
    {
        var run = await VmProgram.RunAsync("isolate/bad-allow", "--allow", value);
        Assert.Equal(2, run.ExitCode);
        Assert.Contains(expectedError, run.StandardError, StringComparison.Ordinal);
    }

    // World-service requests through the command-line host's services. Services:
    // console 1 (writeLine op 2), fs 2 (open op 1), clock 3 (nowMs op 1), args 4
    // (count op 1, get op 2). Negative result errors are VM outcomes: -3 budget
    // exhausted.
    // spec: CONTRACT-SERVICE-002, CONTRACT-SERVICE-004(2), CONTRACT-SERVICE-004(3)
    [Fact]
    public async Task ServiceRequestsReachHostServicesThroughGrants()
    {
        var run = await VmProgram.RunAsync("isolate/service-requests", "--", "alpha", "beta");

        Assert.True(run.ExitCode == 42, run.StandardError);
        Assert.Equal("printed by request\n", run.StandardOutput);
    }

    // spec: CONTRACT-SERVICE-005(2), CONTRACT-DELEGATE-002
    [Fact]
    public async Task ServiceCapabilitiesDelegateByCaptureWithoutAnAmbientGrant()
    {
        // The child holds no console grant, but the console capability it
        // captured was re-minted in its table, so it can print through it.
        var run = await VmProgram.RunAsync("isolate/service-delegation");

        Assert.True(run.ExitCode == 42, run.StandardError);
        Assert.Equal("delegated\n", run.StandardOutput);
    }

    // spec: CONTRACT-SERVICE-003(2), VM-CAP-006
    [Fact]
    public async Task ServiceAdmissionReportsAnExhaustedRequestBudgetAsAResult()
    {
        var run = await VmProgram.RunAsync("isolate/service-budget");

        Assert.True(run.ExitCode == 42, run.StandardError);
    }

    // spec: CONTRACT-SERVICE-002, CONTRACT-SERVICE-003
    [Fact]
    public async Task FileServiceErrorsAreResultsAndRightsAreEnforced()
    {
        // fs errors: 1 open failed, 2 denied. The child may only read.
        var run = await VmProgram.RunAsync("isolate/service-fs-errors");

        Assert.True(run.ExitCode == 42, run.StandardError);
    }

    // A generated client checks the contract it was built from against the one
    // the host registered (CONTRACT-SERVICE-004). 1999118142 is the FNV-1a
    // hash of "rill.service.console" and must equal ConsoleService.contractId()
    // in the generated service bindings; the console contract is at version 3.
    // spec: CONTRACT-SERVICE-004(8), CONTRACT-SERVICE-004(9), CONTRACT-SERVICE-004(11)
    [Theory]
    [InlineData("service-bind-other-contract", "trap ServiceContractMismatch: service bind: the console service answers a different contract")]
    [InlineData("service-bind-newer-client", "trap ServiceContractMismatch: service bind: the console client wants version 99 and the service answers version 3")]
    public async Task BindingRefusesAContractTheServiceDoesNotAnswer(
        string name, string expectedTrap)
    {
        var run = await VmProgram.RunAsync("isolate/" + name);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expectedTrap, run.StandardError, StringComparison.Ordinal);
    }

    // The other direction is admitted: requests and embedded shapes are frozen,
    // and only operations and top-level response suffixes may be added.
    // spec: CONTRACT-SERVICE-004(9), CONTRACT-SERVICE-004(11)
    [Fact]
    public async Task AnOlderClientBindsToANewerService()
    {
        var run = await VmProgram.RunAsync("isolate/service-bind-older-client");

        Assert.True(run.ExitCode == 42, run.StandardError);
    }

    // spec: CONTRACT-SERVICE-003(1)
    [Theory]
    [InlineData("service-unknown-op", "trap InvalidCallArgs: service request: unknown clock operation 9")]
    [InlineData("service-negative-deadline", "trap InvalidCallArgs: service request: negative deadline")]
    public async Task MalformedServiceRequestsTrap(string name, string expectedTrap)
    {
        var run = await VmProgram.RunAsync("isolate/" + name);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expectedTrap, run.StandardError, StringComparison.Ordinal);
    }

    // spec: VM-CAP-006
    [Fact]
    public async Task BudgetsAreReturnedWhenIsolatesFibersAndMailboxesEnd()
    {
        var run = await VmProgram.RunAsync("isolate/budget-return", "--max-isolates", "1");

        Assert.True(run.ExitCode == 42, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    // spec: VM-CAP-001(4)
    [Fact]
    public async Task GrantRightsReportsTheAmbientGrantWithoutTrapping()
    {
        var run = await VmProgram.RunAsync("isolate/grant-rights", "--allow", "console", "--allow", "fs", "--allow", "clock", "--allow", "spawn");

        Assert.True(run.ExitCode == 42, run.StandardError);
    }
}
