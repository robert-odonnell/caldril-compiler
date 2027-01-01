using System.Collections.Concurrent;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed partial class ModuleVerifierTests
{
    // spec: VM-VER-010(6). The handler sees a miss even when the
    // provider's successful result would replace the killed register.
    [Theory]
    [InlineData(OpCode.Await)]
    [InlineData(OpCode.ProviderCreate)]
    public async Task MissFollowsTheHandlerBeforeAResultWrite(OpCode op)
    {
        byte[] operation = op == OpCode.Await
            ? [(byte)op, .. Reg(8), 0]
            : [(byte)op, .. Reg(7), .. Reg(10), .. Reg(0)];
        byte[] steps = [(byte)OpCode.TryElem, .. Reg(7), .. Reg(9), .. Reg(4), .. BitConverter.GetBytes(0),
            .. operation, (byte)OpCode.Return, .. Reg(0)];
        var handler = new InstructionOffset((uint)(OperandMark.Length + steps.Length));
        byte[] Code(int source) => [.. steps, (byte)OpCode.Move, .. Reg(7), .. Reg(source)];
        var image = OperandModule(Code(6), missFrame: true,
            handlers: [new ExceptionHandler(ExceptionHandlerKind.Catch, handler, TrapCode.InvalidArray)]);
        var check = ModuleVerifier.Verify(image);
        Assert.True(check.IsValid, string.Join("\n", check.Errors));
        var errors = ModuleVerifier.Verify(WithOperandCode(image, Code(7))).Errors;
        Assert.Contains("unproven register", Assert.Single(errors), StringComparison.Ordinal);
        var bytes = ModuleContentDigest.Serialize(image);
        var wrong = new ConcurrentBag<string>();
        await VmRefusals.CheckAsync([("fresh", bytes, true), ("stale", ReplaceOperandCode(bytes, Code(6), Code(7)), false)], wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));
    }

    // spec: VM-VER-010(6), OPCODE-010(4), VM-VER-014(9)
    [Fact]
    public async Task UnitMissCannotExposeAResultFromAnEarlierIteration()
    {
        byte[] Attempt(int output = 7, int text = 6, int key = 4, int miss = 3, int read = 6) =>
            [174, .. Reg(output), .. Reg(text), .. Reg(key), .. BitConverter.GetBytes(miss),
                (byte)OpCode.Return, .. Reg(0), (byte)OpCode.Move, .. Reg(6), .. Reg(read)];
        var valid = Attempt();
        var image = OperandModule(valid);
        var subject = image.Functions[1];
        var frame = subject.Body.Frame;
        frame = frame with { Registers = frame.Registers.SetItem(7, frame.Registers[6]) };
        image = image with
        {
            Functions = image.Functions.SetItem(1, subject with { Body = subject.Body with { Frame = frame } })
        };
        var baseline = ModuleContentDigest.Serialize(image);
        List<(string, byte[], bool)> files = [("valid", baseline, true)];
        foreach (var code in new[] { Attempt(output: 6), Attempt(output: 1), Attempt(output: 65535),
            Attempt(text: 1), Attempt(text: 65535), Attempt(key: 6), Attempt(key: 65535),
            Attempt(read: 7), Attempt(miss: 1), Attempt(miss: -1), Attempt(miss: int.MaxValue), Attempt(miss: int.MinValue) })
        {
            Assert.False(ModuleVerifier.Verify(WithOperandCode(image, code)).IsValid);
            files.Add((Convert.ToHexString(code), ReplaceOperandCode(baseline, valid, code), false));
        }
        var wrong = new ConcurrentBag<string>();
        await VmRefusals.CheckAsync(files, wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));
    }

    // spec: VM-VER-010(5), VM-VER-012(8), RMOD-SECTIONS-012(2)
    [Fact]
    public async Task BothReadersCheckTheTableAndItsDefaultEvenWhenTheKeyIsConstant()
    {
        byte[] valid = [171,1,0,0,0,0,0, 183,0,0,1,0,0,0, 45,5,0,0,0, 45,0,0,0,0];
        var image = OperandModule(valid);
        var bytes = ModuleContentDigest.Serialize(image);
        List<(string, byte[], bool)> files = [("valid", bytes, true)];
        foreach (var (at, value) in new (int, byte)[]
            { (3,1), (6,255), (8,1), (8,2), (9,255), (10,0), (10,2), (12,1),
              (14,(byte)OpCode.Move), (19,(byte)OpCode.Move), (15,1), (20,1), (23,128) })
        {
            var code = valid.ToArray();
            code[at] = value;
            Assert.False(ModuleVerifier.Verify(WithOperandCode(image, code)).IsValid);
            files.Add((Convert.ToHexString(code), ReplaceOperandCode(bytes, valid, code), false));
        }
        var wrong = new ConcurrentBag<string>();
        await VmRefusals.CheckAsync(files, wrong);
        Assert.True(wrong.IsEmpty, WrongRows(wrong));
    }
}
