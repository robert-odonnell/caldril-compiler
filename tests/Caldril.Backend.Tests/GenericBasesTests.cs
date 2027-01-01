using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// Generic class bases in the backend (phase-3/17-lowering-generics.md, "Generic bases"): a program
// built in IR, compiled to a class type template over a constructed base, stamped by the VM at
// load and run. Expected output follows Caldril's TypeScript profile.
public sealed class GenericBasesTests
{
    private static readonly IrType Number = IrType.Number;
    private static readonly IrType Text = IrType.String;
    private static readonly IrType ClassT = IrType.ClassParameter(0);

    private static IrExpression.Local Get(IrLocal local) => new(local);

    private static IrExpression.Number Num(double value) => new(value);

    private static IrExpression.Intrinsic Show(IrExpression number) => new(IntrinsicId.SourceNumberToString, [number], Text);

    private static IrExpression.Intrinsic ShowBool(IrExpression boolean) => new(IntrinsicId.BoolToString, [boolean], Text);

    private static IrExpression.GetField Field(IrExpression target, int field, IrType type) => new(target, field, type);

    private static IrStatement.SetField SetField(IrExpression target, int field, IrExpression value) => new(target, field, value);

    private static IrStatement.Evaluate Say(LinkedModule std, IrExpression text) => new(Print(std, text));

    private static IrStatement.Evaluate Do(IrExpression expression) => new(expression);

    private static IrFunction Member(string name, IrFunctionKind kind, int owner, ImmutableArray<IrLocal> locals, int parameters, IrType result, params IrStatement[] body) =>
        new(name, kind, owner, parameters, locals, result, [.. body]);

    // class Node<T> {
    //   value: T;
    //   constructor(value: T) { this.value = value; }
    //   get(): T { return this.value; }
    //   self(): Node<T> { return this; }
    // }
    // class Leaf<T> extends Node<T> {
    //   tag: number;
    //   constructor(value: T, tag: number) { super(value); this.tag = tag; }
    //   override self(): Node<T> { this.tag = this.tag + 1; return this; }
    // }
    // const l = new Leaf<number>(2.5, 7);
    // const n: Node<number> = l;
    // console.log(n.get());
    // console.log(n.self().value);
    // for (let i = 0; i < 3000; i++) { new Node<string>("garbage"); }   // then a forced collection
    // console.log(l.tag);
    // console.log(l.value);
    // console.log(n instanceof Leaf);   // Leaf<number>: n's type fixes it
    // const o = new Node<number>(1);
    // console.log(o instanceof Leaf);
    // console.log(o.self().value);
    //
    // `self()` returns a constructed type: its call through the slot carries evidence that
    // names `Node<number>` as a closed identity, which the RMOD verifier's substitution of the
    // slot's signature now gives too (17-lowering-generics.md, section 4, decision 1).
    // spec: VM-GEN-010(2), VM-GEN-010(3), VM-GEN-010(4), VM-GEN-010(5)
    [Fact]
    public async Task ALeafOverANodeRunsThroughItsBaseSlotsAndSurvivesACollection()
    {
        var run = await Toolchain.EmitAndRunAsync(LeafProgram);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("2.5\n2.5\n8\n2.5\ntrue\nfalse\n1\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The Leaf template's base is Node<T> over its own parameter; get() is Inherited, self()
    // its own template.
    [Fact]
    public async Task TheLeafTemplateNamesItsConstructedBaseAndInheritsItsSlot()
    {
        var image = ModuleEmitter.Emit(LeafProgram(await Toolchain.StandardLibraryAsync()));
        var leaf = Assert.IsType<TypeTemplateDefinition.Class>(image.TypeTemplates.Single(static template => template.Identity.Name == "Leaf"));
        Assert.IsType<Caldril.Modules.ModuleTypeReference.Constructed>(leaf.BaseType);
        Assert.IsType<CallableBindingRecipe.Inherited>(leaf.VTable[0].Implementation);
        Assert.IsType<CallableBindingRecipe.Template>(leaf.VTable[1].Implementation);
        Assert.Equal("tag", Assert.Single(leaf.Layout.Fields).Name);
    }

    private static ExecutableProgram LeafProgram(LinkedModule std)
    {
        var nodeSelf = IrType.ConstructedOf(0);
        var leafSelf = IrType.ConstructedOf(1);
        var nodeNumber = IrType.ConstructedOf(2);
        var leafNumber = IrType.ConstructedOf(3);
        var nodeString = IrType.ConstructedOf(4);
        var node = new IrClass("Node", null, [new IrField("value", ClassT)], [1, 2]) { TypeParameterCount = 1 };
        var leaf = new IrClass("Leaf", 0, [new IrField("value", ClassT), new IrField("tag", Number)], [IrClass.InheritedSlot, 4])
        {
            TypeParameterCount = 1,
            BaseArguments = [ClassT],
        };

        var nodeThis = new IrLocal(0, "this", nodeSelf);
        var leafThis = new IrLocal(0, "this", leafSelf);
        var value = new IrLocal(1, "value", ClassT);
        var tag = new IrLocal(2, "tag", Number);
        var nodeConstructor = Member("constructor", IrFunctionKind.Constructor, 0, [nodeThis, value], 1, IrType.Void,
            SetField(Get(nodeThis), 0, Get(value)));
        var get = Member("get", IrFunctionKind.Method, 0, [nodeThis], 0, ClassT, new IrStatement.Return(Field(Get(nodeThis), 0, ClassT)));
        var self = Member("self", IrFunctionKind.Method, 0, [nodeThis], 0, nodeSelf, new IrStatement.Return(Get(nodeThis)));
        var leafConstructor = Member("constructor", IrFunctionKind.Constructor, 1, [leafThis, value, tag], 2, IrType.Void,
            Do(new IrExpression.Call(new IrCallee.Generic(0, [ClassT]), [Get(leafThis), Get(value)], IrType.Void)),
            SetField(Get(leafThis), 1, Get(tag)));
        var leafSelfMethod = Member("self", IrFunctionKind.Method, 1, [leafThis], 0, nodeSelf,
            SetField(Get(leafThis), 1, new IrExpression.Binary(IrBinaryOperator.Add, Field(Get(leafThis), 1, Number), Num(1), Number)),
            new IrStatement.Return(Get(leafThis)));

        var l = new IrLocal(0, "l", leafNumber);
        var n = new IrLocal(1, "n", nodeNumber);
        var i = new IrLocal(2, "i", Number);
        var o = new IrLocal(3, "o", nodeNumber);
        IrExpression Through(IrLocal receiver, int slot, int method, IrType result) =>
            new IrExpression.Call(new IrCallee.GenericVirtual(nodeNumber, slot, method), [Get(receiver)], result);
        var main = new IrFunction("main", IrFunctionKind.Free, null, 0, [l, n, i, o], IrType.ExitCode,
        [
            new IrStatement.Assign(l, new IrExpression.NewGeneric(leafNumber, 3, [Num(2.5), Num(7)])),
            new IrStatement.Assign(n, Get(l)),
            Say(std, Show(Through(n, 0, 1, Number))),
            Say(std, Show(Field(Through(n, 1, 2, nodeNumber), 0, Number))),
            new IrStatement.Assign(i, Num(0)),
            new IrStatement.Loop(new IrExpression.Binary(IrBinaryOperator.Less, Get(i), Num(3000), IrType.Boolean),
                [Do(new IrExpression.NewGeneric(nodeString, 0, [new IrExpression.String("garbage")]))],
                [new IrStatement.Assign(i, new IrExpression.Binary(IrBinaryOperator.Add, Get(i), Num(1), Number))]),
            Say(std, Show(Field(Get(l), 1, Number))),
            Say(std, Show(Field(Get(l), 0, Number))),
            Say(std, ShowBool(new IrExpression.InstanceOfGeneric(Get(n), leafNumber))),
            new IrStatement.Assign(o, new IrExpression.NewGeneric(nodeNumber, 0, [Num(1)])),
            Say(std, ShowBool(new IrExpression.InstanceOfGeneric(Get(o), leafNumber))),
            Say(std, Show(Field(Through(o, 1, 2, nodeNumber), 0, Number))),
        ]);
        return Program(std, [node, leaf], [main], []) with
        {
            Templates = [nodeConstructor, get, self, leafConstructor, leafSelfMethod],
            ConstructedTypes =
            [
                new IrConstructedType(0, [ClassT]),
                new IrConstructedType(1, [ClassT]),
                new IrConstructedType(0, [Number]),
                new IrConstructedType(1, [Number]),
                new IrConstructedType(0, [Text]),
            ],
        };
    }

    // ---- the RMOD verifier's mirror of the loader's rules -------------

    private static async Task<(ModuleImage Image, int Leaf)> LeafImageAsync()
    {
        var image = ModuleEmitter.Emit(LeafProgram(await Toolchain.StandardLibraryAsync()));
        var leaf = image.TypeTemplates.Select((template, index) => (template, index)).Single(static pair => pair.template.Identity.Name == "Leaf").index;
        return (image, leaf);
    }

    private static ModuleImage WithLeaf(ModuleImage image, int leaf, Func<TypeTemplateDefinition.Class, TypeTemplateDefinition.Class> change) =>
        image with { TypeTemplates = image.TypeTemplates.SetItem(leaf, change((TypeTemplateDefinition.Class)image.TypeTemplates[leaf])) };

    private static void Refused(ModuleImage image, string error)
    {
        var verification = ModuleVerifier.Verify(image);
        Assert.Contains(verification.Errors, candidate => candidate.Contains(error, StringComparison.Ordinal));
    }

    // The emitted module verifies, round-trips through RMOD bytes with its Inherited recipe
    // (wire kind 2), and is refused when the recipe or the base is misplaced.
    // spec: VM-GEN-010(1), VM-GEN-010(5), VM-GEN-010(6), CMP-GENERICS-011(2), CMP-GENERICS-014(4), CMP-GENERICS-016(2), RMOD-TEMPLATE-004(1)
    [Fact]
    public async Task TheVerifierMirrorsTheLoadersGenericBaseRules()
    {
        var (image, leaf) = await LeafImageAsync();
        Assert.True(ModuleVerifier.Verify(image).IsValid, string.Join("\n", ModuleVerifier.Verify(image).Errors));

        var bytes = new System.Buffers.ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, bytes);
        var decoded = ModuleReader.Read(bytes.WrittenMemory);
        var decodedLeaf = Assert.IsType<TypeTemplateDefinition.Class>(decoded.TypeTemplates[leaf]);
        Assert.IsType<CallableBindingRecipe.Inherited>(decodedLeaf.VTable[0].Implementation);
        Assert.IsType<Caldril.Modules.ModuleTypeReference.Constructed>(decodedLeaf.BaseType);

        // Inherited is valid only in a class template's dispatch.
        Refused(WithLeaf(image, leaf, static @class => @class with { ClosureBody = CallableBindingRecipe.Inherited.Instance }),
            "Inherited recipe is valid only in a class template's dispatch");
        // ... and only for a slot the base declares.
        Refused(WithLeaf(image, leaf, static @class => @class with
        {
            VTable = @class.VTable.Add(@class.VTable[0] with { Slot = 2 }),
        }), "is Inherited, but its base declares no such slot");
        // An override keeps the base slot's signature.
        Refused(WithLeaf(image, leaf, static @class => @class with
        {
            VTable = @class.VTable.SetItem(1, @class.VTable[1] with
            {
                Signature = new Caldril.Modules.FunctionSignature([], new Caldril.Modules.ModuleTypeReference.Closed(
                    new Caldril.Modules.ClosedModuleTypeUse(new Caldril.Modules.ModuleTypeIdentity.BuiltIn(Caldril.Modules.ModuleBuiltInType.Float64), Caldril.Modules.ModuleNullability.NonNullable))),
            }),
        }), "vtable entry 1 signature does not match its base slot");
        // A base is a class type template: not a type parameter.
        Refused(WithLeaf(image, leaf, static @class => @class with
        {
            BaseType = new Caldril.Modules.ModuleTypeReference.GenericParameter(Caldril.Modules.GenericParameterOwnerKind.Type, 0, Caldril.Modules.ModuleNullability.NonNullable),
        }), "base type must be Object, a closed non-generic class, or a class type constructed over a class type template");
        // A capture cell cannot derive from a constructed class.
        Refused(WithLeaf(image, leaf, static @class => @class with { IsCell = true }),
            "is a capture cell or closure environment and cannot derive from a constructed class");
    }
}
