using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// The verifier's stricter checks, as far as one module shows
// them: a closure call's site signature, its typed result and closure registers, and an aggregate
// return's address register. The loader repeats them natively and in WASM
// (components/caldril-vm/tests/portable/stricter_checks_tests.cpp), and adds the run-time checks of the closure each
// call receives and of field and indirect access.
public sealed partial class ModuleVerifierTests
{
    private static ModuleParameterType ClosureParameter(ModuleTypeIdentity type) =>
        new(FlowReference(type), ModulePassStyle.Value, ModuleMutability.Immutable);

    // Closure evidence at pc 0 through the function type `type`, whose signature is `parameters` ->
    // `result`.
    private static IndirectCallEvidence ClosureEvidence(
        ModuleTypeIdentity type, ModuleTypeIdentity result, ModuleTypeIdentity[] parameters, uint slot = 0,
        IndirectCallDispatchKind kind = IndirectCallDispatchKind.Closure, uint pc = 0) =>
        new(new InstructionOffset(pc), kind, FlowReference(type), slot,
            new FunctionSignature([.. parameters.Select(ClosureParameter)], FlowReference(result)));

    // main: a closure call from r1 (r1 the closure, r2 an i32) into `result`, then return 0; r0 to r2 are `window`.
    private static string[] ClosureCallErrors(
        ImmutableArray<ValueSlotDescriptor> window, string fragment, params IndirectCallEvidence[] evidence) =>
        ClosureCallErrors(window, 0, fragment, evidence);

    private static string[] ClosureCallErrors(
        ImmutableArray<ValueSlotDescriptor> window, int result, string fragment, params IndirectCallEvidence[] evidence) =>
        FlowErrors(FlowModule(window, [(byte)OpCode.CallClosureWindow, 1, 0, (byte)result, (byte)(result >> 8), .. ReturnZero], mainEvidence: [.. evidence]), fragment);

    private static ImmutableArray<ValueSlotDescriptor> TypedWindow =>
        [FlowSlot(MoveF64), FlowSlot(FlowFunction(MoveF64, MoveI32)), FlowSlot(MoveI32)];

    // spec: VM-VER-008(4), VM-VER-019
    [Theory]
    [InlineData(1, 3, true, true)]
    [InlineData(1, 2, true, false)] // f64 result in an i32 register
    [InlineData(1, 65535, true, false)]
    [InlineData(2, 3, true, false)] // i32 receiver
    [InlineData(3, 3, true, false)] // argument extends beyond the frame
    [InlineData(1, 3, false, false)]
    public void ClosureWindowsUseTypedRegistersAndSiteEvidence(int first, int dest, bool evidence, bool valid)
    {
        var function = FlowFunction(MoveF64, MoveI32);
        foreach (var op in new[] { OpCode.CallClosureWindow, OpCode.CallAdapted })
        {
            byte[] code = [(byte)op, .. Reg(first), (byte)dest, (byte)(dest >> 8), .. ReturnZero];
            var image = FlowModule([FlowSlot(MoveI32), FlowSlot(function), FlowSlot(MoveI32), FlowSlot(MoveF64)],
                code, mainEvidence: evidence ? [ClosureEvidence(function, MoveF64, [MoveI32])] : []);
            Assert.Equal(valid, ModuleVerifier.Verify(image).Errors.IsEmpty);
        }
    }

    // spec: VM-LOAD-015(1)
    [Fact]
    public void RmodV6RuleClosureEvidenceNamesACallClosureWithSlotZeroAndItsArguments()
    {
        var site = ClosureEvidence(FlowFunction(MoveF64, MoveI32), MoveF64, [MoveI32]);
        // Every closure call names its site signature (14, item 64).
        Assert.Single(ClosureCallErrors(TypedWindow, "closure call has no Closure evidence naming its site signature"));
        Assert.Empty(ClosureCallErrors(TypedWindow, "indirect-call evidence", site));
        Assert.Empty(ClosureCallErrors(TypedWindow, "closure call has no Closure evidence", site));
        Assert.Single(ClosureCallErrors(TypedWindow, "slot 1 of a closure call is not 0",
            ClosureEvidence(FlowFunction(MoveF64, MoveI32), MoveF64, [MoveI32], slot: 1)));
        Assert.Single(ClosureCallErrors(TypedWindow, "dispatch kind Virtual does not match CallClosureWindow",
            ClosureEvidence(FlowFunction(MoveF64, MoveI32), MoveF64, [MoveI32], kind: IndirectCallDispatchKind.Virtual)));
        Assert.Single(ClosureCallErrors(TypedWindow, "duplicates evidence", site, site));
        Assert.Single(ClosureCallErrors(TypedWindow, "does not identify an indirect call instruction",
            ClosureEvidence(FlowFunction(MoveF64, MoveI32), MoveF64, [MoveI32], pc: 5)));
    }

    // spec: VM-VER-019(2), VM-VER-019(5)
    [Fact]
    public void RmodV6RuleAClosureSiteSignatureIsAFunctionTypesOwn()
    {
        Assert.Single(ClosureCallErrors(TypedWindow, "a closure call's site signature does not name a function type",
            ClosureEvidence(MovesNominal("Base"), MoveF64, [MoveI32])));
        Assert.Single(ClosureCallErrors(TypedWindow, "a closure call's site signature is not its function type's",
            ClosureEvidence(FlowFunction(MoveF64, MoveI32), MovesNominal("Base"), [MoveI32])));
        Assert.Empty(ClosureCallErrors(TypedWindow, "site signature",
            ClosureEvidence(FlowFunction(MoveF64, MoveI32), MoveF64, [MoveI32])));
    }

    // spec: VM-VER-015(7), VM-VER-015(9), VM-VER-019(3), VM-VER-019(5)
    [Fact]
    public void RmodV6RuleAClosureCallMayWriteATypedResultItsSiteSignatureGives()
    {
        var site = ClosureEvidence(FlowFunction(MoveF64, MoveI32), MoveF64, [MoveI32]);
        ImmutableArray<ValueSlotDescriptor> Window(ValueSlotDescriptor result, ValueSlotDescriptor closure) =>
            [result, closure, FlowSlot(MoveI32)];
        var closure = FlowSlot(FlowFunction(MoveF64, MoveI32));
        // Without a site signature the call is refused, whatever its result register (VM-LOAD-015(1)).
        Assert.Single(ClosureCallErrors(Window(FlowSlot(MoveF64), closure), "closure call has no Closure evidence naming its site signature"));
        Assert.Empty(ClosureCallErrors(Window(FlowSlot(MoveF64), closure), "call", site));
        Assert.Single(ClosureCallErrors(Window(FlowSlot(MoveI32), closure), "call window", site));
        // A void site names no result register.
        var quiet = FlowFunction(FlowVoid, MoveI32);
        Assert.Empty(ClosureCallErrors(Window(FlowSlot(MoveI32), FlowSlot(quiet)), RmodV6Catalog.NoCallResult, "call",
            ClosureEvidence(quiet, FlowVoid, [MoveI32])));
        Assert.Single(ClosureCallErrors(Window(FlowSlot(MoveI32), FlowSlot(quiet)), "call window",
            ClosureEvidence(quiet, FlowVoid, [MoveI32])));
        // The closure register agrees with the site's function type.
        Assert.Single(ClosureCallErrors(Window(FlowSlot(MovesNominal("Base")), closure), "receiver disagrees with its dispatch type",
            ClosureEvidence(FlowFunction(MovesNominal("Base"), MoveI32), MovesNominal("Base"), [MoveI32])));
    }

    // A module whose `make` declares `result` and returns r0, a `value` register.
    private static ModuleImage StructModule(ModuleTypeIdentity result, ValueSlotDescriptor value)
    {
        var builder = new ModuleBuilder(MovesModule);
        var i32 = builder.InternType(MoveI32);
        builder.InternType(MoveHandle);
        var pair = builder.InternType(MovesNominal("Pair"));
        builder.AddTypeLayout(pair, new ModuleTypeLayout(ModuleLayoutKind.Struct, 0, 8, 4,
            [new(0, 4, 4, false, false, i32), new(4, 4, 4, false, false, i32)], []));
        builder.InternType(result);
        builder.AddFunction(new CompiledFunction(FlowSymbol("make"), new FunctionSignature([], FlowReference(result)),
            new FunctionBodyImage(new FunctionFrame(1, 0, 0, 0, 0, [value], [], [], []),
                ImmutableArray.Create<byte>((byte)OpCode.Return, 0, 0), [], [], [], [], [])));
        return builder.Build();
    }

    // spec: VM-VER-020(1), VM-VER-020(3), VM-VER-020(4)
    [Fact]
    public void RmodV6RuleAStructIsReturnedAsItsBox()
    {
        var pair = MovesNominal("Pair");
        string[] Errors(ValueSlotDescriptor value) => [.. ModuleVerifier.Verify(StructModule(pair, value)).Errors];
        Assert.Empty(Errors(MoveSlot(CompilerValueKind.Reference, pair)));
        Assert.Empty(Errors(FlowSlot(MoveHandle, ValueSlotRole.Transport)));
        Assert.Contains("RET cannot return Int32 from a function declared to return Pair",
            Assert.Single(Errors(FlowSlot(MoveI32))), StringComparison.Ordinal);
    }
}
