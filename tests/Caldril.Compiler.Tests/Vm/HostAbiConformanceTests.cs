using System.Diagnostics;
using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using Caldril.Compiler.Tests.Driver;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Compiler.Tests.Vm;

// Program scenarios of the C Host ABI client (components/caldril-vm/tests/abi/rill_host_conformance.c).
// Each hands a compiled program to the client and requires the client's checks to
// pass (CONTRACT-HOST-ABI, CONTRACT-NATIVE-RUN).
public sealed class HostAbiConformanceTests
{
    // spec: HOST-NATIVE-004(3), HOST-NATIVE-004(4), VM-TRAP-011(3)
    [Fact]
    public Task ShutdownCleanupTrapOverridesCancellation() => RunScenarioAsync("shutdown-trap");

    // spec: CONTRACT-HOST-003(2), CONTRACT-HOST-004(1), CONTRACT-HOST-004(2), CONTRACT-HOST-006(1), CONTRACT-HOST-006(3), CONTRACT-HOST-006(4), CONTRACT-HOST-006(5)
    [Fact]
    public Task TextBuffersVersionFeaturesAndStructSizesFollowTheAbi() => RunScenarioAsync("text-layout");

    // rill_budget's struct_size ends at a field boundary: ABI 2.0's 20 bytes or
    // a field of 2.1's optional tail. Any other size is refused and changes
    // nothing, and a 20-byte budget reads no tail.
    // spec: CONTRACT-HOST-006(3), CONTRACT-HOST-006(4), CONTRACT-HOST-006(6)
    [Fact]
    public Task BudgetSizesEndAtAFieldAndARefusedSizeChangesNothing() => RunScenarioAsync("abi-budget-sizes");

    // spec: CONTRACT-HOST-002(1), CONTRACT-HOST-002(6), CONTRACT-HOST-008(3), CONTRACT-HOST-008(8), VM-MACH-008(3)
    [Theory]
    [InlineData("frozen-run")]
    [InlineData("frozen-debug")]
    public Task StartingRunOrDebugFreezesHostAuthority(string scenario) => RunScenarioAsync(scenario);

    // spec: CONTRACT-HOST-003(1), CONTRACT-HOST-007(2), HOST-NATIVE-001(1)
    [Fact]
    public Task LoadedModuleBytesAreCopiedAndRootTraceRunsOnCallingThread() => RunScenarioAsync("clause-copy");

    // spec: HOST-NATIVE-004(5)
    [Fact]
    public Task ShutdownRequestedBeforeRunExecutesNoInstructions() => RunScenarioAsync("clause-preshutdown");

    // spec: CONTRACT-HOST-002(5), HOST-NATIVE-002(3)
    [Fact]
    public Task DefaultHostHasNoGrantsAndAllowsFibersAndMailboxesWithoutBudget() => RunScenarioAsync("clause-defaults");

    // spec: CONTRACT-HOST-002(4), HOST-NATIVE-002(2)
    [Theory]
    [InlineData("budget-isolates")]
    [InlineData("budget-fibers")]
    [InlineData("budget-queue")]
    [InlineData("budget-requests")]
    public Task EachHostBudgetResourceIsEnforced(string scenario) => RunScenarioAsync(scenario);

    // spec: CONTRACT-HOST-003(1), CONTRACT-HOST-003(3), CONTRACT-HOST-003(5), HOST-NATIVE-003(3), HOST-NATIVE-002(3)
    [Fact]
    public Task PendingRequestBytesAndOpaqueClientSurviveOtherFiberCallbacks() => RunScenarioAsync("request-lifetime");

    // spec: HOST-NATIVE-004(3)
    [Fact]
    public Task ShutdownRunsFinallyBeforeReturningItsExit() => RunScenarioAsync("shutdown-finally");

    // spec: HOST-NATIVE-003(1), VM-MACH-008(4)
    [Theory]
    [InlineData("thread-complete")]
    [InlineData("thread-shutdown")]
    public Task TheFourConcurrentVerbsWorkFromAServiceWorkerThread(string scenario) => RunScenarioAsync(scenario);

    // spec: CONTRACT-HOST-008(6), CONTRACT-HOST-003(4), RMOD-SECTIONS-007(3), RMOD-SECTIONS-007(4)
    [Theory]
    [InlineData("nested-debug")]
    [InlineData("nested-debug-untyped")]
    public Task NestedDebugReferencesAreHandlesAndCollectedValuesAreNotReadable(string scenario) => RunScenarioAsync(scenario);

    // spec: CONTRACT-HOST-005
    [Fact]
    public Task PrintReachesTheHostConsoleService() => RunScenarioAsync("console");

    // spec: CONTRACT-HOST-004(3), CONTRACT-HOST-004(4), HOST-NATIVE-001(2), CONTRACT-HOST-001
    [Fact]
    public Task TrapsProduceAStructuredExitRecord() => RunScenarioAsync("trap");

    // A module-defined error code reports RILL_TRAP_PROGRAM_CODE (31) with
    // its display name (Host ABI 2.1). Caldril has no syntax for codes yet, so the scenario
    // gives the compiled module one in ERROR_CODES and points its THROW at it.
    // spec: CONTRACT-HOST-004(3), CONTRACT-HOST-006(4), VM-TRAP-014(3)
    [Fact]
    public Task AProgramCodeReportsProgramCodeAndItsDisplayName() => RunScenarioAsync("program-code");

    // spec: HOST-NATIVE-004(1), HOST-NATIVE-004(2), HOST-NATIVE-004(4), CONTRACT-SERVICE-002
    [Fact]
    public Task ShutdownCancelsAWaitingRequest() => RunScenarioAsync("shutdown");

    // A task that faults with nobody joining it fails the run, and the host
    // reads that from the exit record it already reads: TRAPPED, the fault's
    // code and message, and a report that says the fiber was never joined.
    // In the shutdown form the host asks the machine to stop while the entry
    // waits on a read, after the task faulted; the lost failure still decides
    // the exit, which is TRAPPED rather than SHUTDOWN (14,
    // item 27).
    // spec: VM-FIBER-011(4), VM-FIBER-011(5), CONTRACT-HOST-004(3), CONTRACT-HOST-004(4)
    [Theory]
    [InlineData("task-fault")]
    [InlineData("task-fault-shutdown")]
    public Task AnUnjoinedTaskFaultIsTheExitRecordsTrap(string scenario) => RunScenarioAsync(scenario);

    // spec: CONTRACT-SERVICE-002
    [Fact]
    public Task CompletionAfterTheDeadlineIsDiscarded() => RunScenarioAsync("late");

    // A service the machine knows nothing about: kind 37 exists only because
    // the conformance host registered a contract for it (ABI 1.3). The
    // program reaches it exactly as it reaches console or fs.
    // spec: CONTRACT-HOST-002(2), CONTRACT-HOST-002(3), CONTRACT-HOST-005, CONTRACT-SERVICE-004(2), CONTRACT-SERVICE-004(3)
    [Fact]
    public Task AHostDefinedServiceAnswersItsOwnContract() => RunScenarioAsync("custom");

    // A host that implements no service itself and links rill_stdhost instead
    //. The console, clock and args it opted in to have to
    // answer for the program to print, read the clock, and see the three
    // arguments the host handed it.
    // spec: CONTRACT-HOST-005
    [Fact]
    public Task TheStandardServicesWorkThroughTheirOwnLibrary() => RunScenarioAsync("stdhost");

    // spec: CONTRACT-HOST-008(1), CONTRACT-HOST-008(2), CONTRACT-HOST-008(4), CONTRACT-HOST-008(5), CONTRACT-HOST-008(9), CONTRACT-HOST-001
    [Fact]
    public Task DebuggingStepsBreaksAndReadsFrames() => RunScenarioAsync("debug");

    // spec: CONTRACT-SERVICE-004(11)
    [Fact]
    public Task ErrorLineIsRefusedBeforeAnOlderHostReceivesARequest() => RunScenarioAsync("io-console-v2");

    [Fact]
    public Task AMainsReturnIsTheExitRecordsValue() => RunScenarioAsync("clause-exit");

    // spec: SERVICE-IO-009(6)
    [Fact]
    public Task GrantedServiceWithoutARegisteredImplementationIsPeerTerminated() => RunScenarioAsync("clause-unregistered");

    internal static async Task RunScenarioAsync(string scenario, string? program = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"caldril-host-abi-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var modulePath = VmProgram.Publish("host/" + (program ?? scenario), directory);
            if (scenario == "program-code")
            {
                var image = ModuleReader.Read(await File.ReadAllBytesAsync(modulePath));
                var index = image.Functions.IndexOf(image.Functions.Single(static function => function.Identity.Name == "main"));
                var function = image.Functions[index];
                var bytes = function.Body.Code.ToArray();
                // THROW AssertFail (opcode 49, u16 17) becomes THROW of ERROR_CODES entry 0.
                var at = Enumerable.Range(0, bytes.Length - 2).Last(position =>
                    bytes[position] == (byte)OpCode.Throw && bytes[position + 1] == 17 && bytes[position + 2] == 0);
                bytes[at + 1] = 0x00;
                bytes[at + 2] = 0x80;
                image = image with
                {
                    Functions = image.Functions.SetItem(index, function with { Body = function.Body with { Code = [.. bytes] } }),
                    ErrorCodes = [new ErrorCodeEntry.Definition(
                        new SymbolIdentity(new SymbolOwnerIdentity.Namespace(image.Identity, new ModuleNamespace(["Api"])),
                            "Failure", SymbolDeclarationKind.ErrorCode, 0),
                        false, null)],
                };
                await File.WriteAllBytesAsync(modulePath, ModuleContentDigest.Serialize(image));
            }

            if (scenario == "nested-debug-untyped")
            {
                var image = ModuleReader.Read(await File.ReadAllBytesAsync(modulePath));
                image = image with
                {
                    TypeLayouts = image.TypeLayouts.ToImmutableDictionary(static pair => pair.Key,
                        static pair => pair.Value with
                        {
                            Fields = [.. pair.Value.Fields.Select(static field => field with { Type = null })]
                        })
                };
                var encoded = new ArrayBufferWriter<byte>();
                RmodV6Writer.Write(image, encoded);
                await File.WriteAllBytesAsync(modulePath, encoded.WrittenSpan.ToArray());
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = VmProgram.LocateVmTool("rill_host_conformance.exe"),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add(scenario);
            startInfo.ArgumentList.Add(modulePath);
            using var process = Process.Start(startInfo) ??
                throw new InvalidOperationException("Could not start the conformance client.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var timeout = HangBackstop.Start();
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                process.Kill(entireProcessTree: true);
                throw new Xunit.Sdk.XunitException($"The '{scenario}' scenario did not exit within {HangBackstop.Text}.");
            }
            Assert.True(
                process.ExitCode == 0,
                $"exit {process.ExitCode}{Environment.NewLine}{await output}{await error}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
