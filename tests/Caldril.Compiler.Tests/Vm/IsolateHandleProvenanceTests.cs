using Caldril.Compiler.Driver;
using System.Text;

namespace Caldril.Compiler.Tests.Vm;

// Isolate handles carry provenance (VM-ISO-010;
// note 14, item 84): a handle is a
// capability in the holder's authority table, so only an isolate that spawned
// the target or was handed its handle can join or cancel it. Source cannot
// write an isolate's number as a handle at all; the tests that hand the VM a
// guessed number bypass the language (components/caldril-vm/tests/portable/isolate_provenance_tests.cpp).
// The three proof programs also run on the WebAssembly VM in
// components/caldril-vm/tests/browser/isolate-provenance-wasm.test.mjs.
public sealed class IsolateHandleProvenanceTests
{
    // spec: VM-ISO-010(2), VM-ISO-010(4), VM-ISO-010(5)
    [Fact]
    public async Task AHandleIsAcceptedWhereItWasSpawnedCapturedOrAttached()
    {
        var run = await VmProgram.RunAsync("isolate-handle/isolate_handle_transfer");

        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(
            string.Join(
                "\n",
                "a captured handle joins in the isolate it was handed to",
                "the spawner's own handle still joins",
                "an attached handle joins in the isolate that received it",
                "a delegated handle cancels, and the spawner joins the cancelled isolate",
                "an observer joins",
                string.Empty),
            run.StandardOutput);
        Assert.Empty(run.StandardError);
    }

    // spec: VM-ISO-010(3), VM-ISO-010(5)
    [Fact]
    public async Task AnObserverCannotCancel()
    {
        var run = await VmProgram.RunAsync("isolate-handle/isolate_handle_observer");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("an observer holds join alone\n", run.StandardOutput);
        Assert.StartsWith(
            "trap InvalidCapability: isolate cancel: isolate handle lacks the required right",
            run.StandardError,
            StringComparison.Ordinal);
    }

    // spec: VM-ISO-010(4), CONTRACT-DELEGATE-001(2)
    [Fact]
    public async Task AHandleWithoutDelegateCannotBeCaptured()
    {
        var run = await VmProgram.RunAsync("isolate-handle/isolate_handle_not_delegable");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("an observer cannot be handed on\n", run.StandardOutput);
        Assert.StartsWith(
            "trap CapabilityWidening: captured capability does not carry the delegate right",
            run.StandardError,
            StringComparison.Ordinal);
    }

    // The source-level misuses of a handle the VM refuses. Rights: delegate 4, join 128,
    // cancel 256.
    // spec: VM-ISO-010(3), VM-ISO-010(4), VM-ISO-010(5), VM-PORT-008(2), CONTRACT-DELEGATE-002
    [Theory]
    [InlineData("join-without-join", "trap InvalidCapability: isolate join: isolate handle lacks the required right")]
    [InlineData("attach-without-delegate", "trap CapabilityWidening: mailbox send-with: attachment does not carry the delegate right")]
    [InlineData("attenuate-wider", "trap CapabilityWidening: attenuate: requested rights exceed the held capability")]
    [InlineData("attenuate-to-a-mailbox-right", "trap CapabilityWidening: attenuate: requested rights exceed the held capability")]
    [InlineData("a-mailbox-taken-as-a-handle", "trap InvalidCapability: isolate join: value is not an isolate handle of this isolate")]
    [InlineData("a-handle-taken-as-a-mailbox", "trap InvalidCapability: mailbox send: value is not a mailbox capability of this isolate")]
    public async Task AMisusedHandleTrapsWithANamedCode(string name, string expectedTrap)
    {
        var run = await VmProgram.RunAsync("isolate-handle/" + name);

        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith(expectedTrap, run.StandardError, StringComparison.Ordinal);
    }
}
