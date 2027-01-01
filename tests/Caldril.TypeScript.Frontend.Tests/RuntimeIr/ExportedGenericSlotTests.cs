using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.Tests.RuntimeIr;

public sealed class ExportedGenericSlotTests
{
    // spec: RMOD-TEMPLATE-007(1)
    [Fact]
    public void AnExportedGenericSlotMustMatchItsMethodDescriptor()
    {
        // The runtime no longer publishes generic dispatch roots. Exercise
        // the module verifier directly with a one-slot backend fixture.
        var owner = new IrClass("Identity", null, [], []) { GenericSlots = [0] };
        var self = new IrLocal(0, "this", IrType.Of(0));
        var value = new IrLocal(1, "value", IrType.FunctionParameter(0));
        var method = new IrFunction("apply", IrFunctionKind.Method, 0, 1, [self, value], value.Type, [Return(Get(value))])
            { TypeParameterCount = 1 };
        var main = new IrFunctionBuilder("main", IrType.ExitCode).Build();
        var image = ModuleEmitter.Emit(IrPrograms.Program([owner], [main], []) with
        {
            Templates = [method],
            Exports = new([], [], [new(0, [])]),
        });
        var root = Assert.Single(image.Contract.Types);
        var type = Assert.IsType<ExportedTypeBody.Closed>(root.Body).Type;
        var bound = Assert.Single(image.GenericDispatch[type]);
        Assert.True(ModuleVerifier.Verify(image).IsValid);

        var hidden = image with { GenericDispatch = image.GenericDispatch.SetItem(type, [bound, bound]) };
        Assert.Contains(ModuleVerifier.Verify(hidden).Errors, e => e.Contains("describe every slot", StringComparison.Ordinal));
        var inherited = image with { GenericDispatch = image.GenericDispatch.SetItem(type, [GenericSlotBinding.Inherited.Instance]) };
        Assert.Contains(ModuleVerifier.Verify(inherited).Errors, e => e.Contains("differs from its method template", StringComparison.Ordinal));
    }

    // spec: VM-GEN-011(1,3,4,6). Exercise the format's virtual templates
    // directly. A linked TypeScript program specializes its own methods.
    [Fact]
    public void VirtualGenericMethodsAreGenericSlotsAndVirtualTemplateCalls()
    {
        var root = new IrClass("Shape", null, [], []) { GenericSlots = [0] };
        var derived = new IrClass("Circle", 0, [], []) { GenericSlots = [1] };
        var inherited = new IrClass("Square", 0, [], []) { GenericSlots = [IrClass.InheritedSlot] };
        static IrFunction Pick(int owner, bool second)
        {
            var self = new IrLocal(0, "this", IrType.Of(owner));
            var a = new IrLocal(1, "a", IrType.FunctionParameter(0));
            var b = new IrLocal(2, "b", a.Type);
            return new IrFunction("pick", IrFunctionKind.Method, owner, 2, [self, a, b], a.Type, [Return(Get(second ? b : a))])
                { TypeParameterCount = 1 };
        }
        var main = new IrFunctionBuilder("main", IrType.ExitCode).Build();
        var receiver = new IrLocal(0, "s", IrType.Of(0));
        var call = new IrExpression.Call(new IrCallee.GenericVirtualMethod(0, 0, [IrType.Number]),
            [Get(receiver), Num(1), Num(2)], IrType.Number);
        var chooser = new IrFunction("choose", IrFunctionKind.Free, null, 1, [receiver], IrType.Number, [Return(call)]);
        var image = ModuleEmitter.Emit(IrPrograms.Program([root, derived, inherited], [main, chooser], []) with
        {
            Templates = [Pick(0, false), Pick(1, true)],
        });
        ModuleTypeId TypeOf(string name) => image.GenericDispatch.Keys.Single(key => image.Types[key] is ModuleTypeIdentity.Nominal nominal && nominal.Name == name);
        var shape = TypeOf("Shape");
        var circle = TypeOf("Circle");
        var square = TypeOf("Square");
        var shapePick = Assert.IsType<GenericSlotBinding.Template>(Assert.Single(image.GenericDispatch[shape]));
        var circlePick = Assert.IsType<GenericSlotBinding.Template>(Assert.Single(image.GenericDispatch[circle]));
        Assert.IsType<GenericSlotBinding.Inherited>(Assert.Single(image.GenericDispatch[square]));
        Assert.Equal("Circle", ((SymbolOwnerIdentity.Type)image.Templates[(int)circlePick.Index.Value].Identity.Owner).Definition.Name);
        var choose = Assert.Single(image.Functions, static function => function.Identity.Name == "choose");
        var patch = Assert.IsType<Caldril.Bytecode.BodyPatchSite.VirtualTemplate>(Assert.Single(choose.Body.Patches,
            static patch => patch is Caldril.Bytecode.BodyPatchSite.VirtualTemplate));
        var instruction = Assert.Single(Instructions.Of(choose.Body.Code), row => row.Offset == patch.Instruction.Value);
        Assert.Equal(Caldril.Bytecode.OpCode.CallVirtualWindow, instruction.OpCode);
        Assert.Equal(1, instruction.Operands[2]);
        var request = Assert.IsType<TemplateTargetIdentity.Callable>(image.Instantiations[patch.Request].Template);
        Assert.Equal(image.Templates[(int)shapePick.Index.Value].Identity, request.Identity);
        Assert.True(ModuleVerifier.Verify(image).IsValid, string.Join("\n", ModuleVerifier.Verify(image).Errors));

        var bytes = new System.Buffers.ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, bytes);
        var decoded = ModuleReader.Read(bytes.WrittenMemory);
        Assert.Equal(image.GenericDispatch.Count, decoded.GenericDispatch.Count);
        Assert.Contains(decoded.Functions.Single(static function => function.Identity.Name == "choose").Body.Patches,
            static patch => patch is Caldril.Bytecode.BodyPatchSite.VirtualTemplate);

        void Refused(ModuleTypeId type, System.Collections.Immutable.ImmutableArray<GenericSlotBinding> slots, string error)
        {
            var verification = ModuleVerifier.Verify(image with { GenericDispatch = image.GenericDispatch.SetItem(type, slots) });
            Assert.Contains(verification.Errors, candidate => candidate.Contains(error, StringComparison.Ordinal));
        }
        Refused(shape, [GenericSlotBinding.Inherited.Instance], "is Inherited, but the class has no base");
        Refused(circle, [shapePick], "is not bound to a method of the class with type parameters of its own");
        Refused(square, [], "has no generic slots");
    }
}
