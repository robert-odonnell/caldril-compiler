using System.Globalization;
using System.Text.RegularExpressions;
using Caldril.Bytecode;

namespace Caldril.Rmod.FragmentTests;

// OPCODE-003 evidence. The producer describes every instruction in
// RmodV6Catalog; the consumer describes the same instructions in kOpInfo. The
// two are written independently, so nothing but this test keeps them aligned.
public sealed class OpcodeCatalogParityTests
{
    private static readonly string[] RepositoryMarkers = ["components/caldril-compiler", "spec", "components/caldril-vm"];

    private static readonly string[] OpcodeHeaderRelativePath =
    [
        "components",
        "caldril-vm",
        "src",
        "runtime",
        "vm",
        "vm_opcodes.h"
    ];

    // The two sides spell the same operand role differently.
    private static readonly Dictionary<OperandRole, string> ConsumerOperandKinds =
        new()
        {
            [OperandRole.None] = "None",
            [OperandRole.Register] = "Reg",
            [OperandRole.WindowBase] = "WindowBase",
            [OperandRole.ResultRegister] = "ResultRegister",
            [OperandRole.Local] = "Local",
            [OperandRole.SignedImmediate32] = "ImmI32",
            [OperandRole.SignedImmediate64] = "ImmI64",
            [OperandRole.UnsignedImmediate32] = "ImmU32",
            [OperandRole.UnsignedImmediate8] = "ImmU8",
            [OperandRole.UnsignedImmediate16] = "ImmU16",
            [OperandRole.Flags16] = "FlagsU16",
            [OperandRole.Function] = "Func",
            [OperandRole.Import] = "Import",
            [OperandRole.Intrinsic] = "Intrinsic",
            [OperandRole.TypeId] = "TypeId",
            [OperandRole.TokenIndex] = "TokenIndex",
            [OperandRole.FieldIndex] = "FieldIndex",
            [OperandRole.BranchDisplacement] = "BranchRel",
            [OperandRole.ArgumentCount] = "ArgCount",
            [OperandRole.InterfaceMethodSlot] = "IfaceMethodSlot",
            [OperandRole.VirtualMethodSlot] = "VtableSlot"
        };

    private sealed record ConsumerInstruction(
        string Mnemonic,
        string Layout,
        IReadOnlyList<string> Operands);

    // spec: OPCODE-003(2)
    [Fact]
    public void RmodV6RuleEveryOperandRoleMapsToAConsumerKind()
    {
        // A new role with no mapping would otherwise silently skip comparison.
        foreach (var role in Enum.GetValues<OperandRole>())
            Assert.True(
                ConsumerOperandKinds.ContainsKey(role),
                $"operand role {role} has no consumer operand kind");
    }

    // spec: OPCODE-003(1), OPCODE-003(2), OPCODE-004(3)
    [Fact]
    public void RmodV6RuleProducerAndConsumerCatalogsDescribeTheSameInstructions()
    {
        var consumer = ReadConsumerCatalog();
        var producer = Enum.GetValues<OpCode>();

        var divergences = new List<string>();
        for (var ordinal = 0; ordinal < consumer.Count; ordinal++)
        {
            if (InModules(consumer[ordinal]) != RmodV6Catalog.TryDescribe((OpCode)ordinal, out _))
                divergences.Add($"[{ordinal}] {consumer[ordinal].Mnemonic} is removed on one side only");
        }

        Assert.Equal(producer.Length, consumer.Count(InModules));

        foreach (var opCode in producer)
        {
            var ordinal = (byte)opCode;
            var expected = RmodV6Catalog.Describe(opCode);
            var actual = consumer[ordinal];

            if (expected.Mnemonic != actual.Mnemonic)
            {
                // Everything below is keyed on the mnemonic, so stop here.
                divergences.Add(
                    $"[{ordinal}] mnemonic: producer '{expected.Mnemonic}', consumer '{actual.Mnemonic}'");
                continue;
            }

            var layout = expected.Layout.ToString();
            if (layout != actual.Layout)
                divergences.Add(
                    $"[{ordinal}] {expected.Mnemonic}: layout: " +
                    $"producer '{layout}', consumer '{actual.Layout}'");

            var operands = expected.Operands.Select(role => ConsumerOperandKinds[role]).ToArray();
            if (!operands.SequenceEqual(actual.Operands))
                divergences.Add(
                    $"[{ordinal}] {expected.Mnemonic}: operands: " +
                    $"producer [{string.Join(", ", operands)}], " +
                    $"consumer [{string.Join(", ", actual.Operands)}]");
        }

        Assert.True(
            divergences.Count == 0,
            "the producer and consumer opcode catalogs disagree:" +
            Environment.NewLine +
            string.Join(Environment.NewLine, divergences));
    }

    // Parses kOpInfo out of the VM header. The ordinal is the row's position,
    // exactly as the VM indexes it.
    // CALL_IMPORT is the loader's own form of a generic call: the VM runs it, and no module holds it.
    private static bool InModules(ConsumerInstruction row) => row.Layout != "Removed" && row.Mnemonic != "CALL_IMPORT";

    private static List<ConsumerInstruction> ReadConsumerCatalog()
    {
        var header = File.ReadAllText(LocateOpcodeHeader());
        var table = Regex.Match(
            header,
            @"constexpr std::array<OpInfo, opCount\(\)> kOpInfo = \{\{(?<rows>.*?)\}\};",
            RegexOptions.Singleline);
        Assert.True(table.Success, "kOpInfo was not found in the VM opcode header");

        var rows = Regex.Matches(
            table.Groups["rows"].Value,
            """
            \{"(?<mnemonic>[A-Z0-9_]+)",\s*OperandLayout::(?<layout>\w+),\s*\{(?<kinds>[^}]*)\},\s*(?<count>\d+)\}
            """,
            RegexOptions.Singleline);

        var catalog = new List<ConsumerInstruction>();
        foreach (Match row in rows)
        {
            var count = int.Parse(row.Groups["count"].Value, CultureInfo.InvariantCulture);
            var kinds = row.Groups["kinds"].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(kind => kind.Split("::")[^1])
                .Take(count)
                .ToArray();

            Assert.Equal(count, kinds.Length);
            catalog.Add(new ConsumerInstruction(
                row.Groups["mnemonic"].Value,
                // U16_U16 on the consumer side, U16U16 on the producer's.
                row.Groups["layout"].Value.Replace("_", string.Empty),
                kinds));
        }

        return catalog;
    }

    private static string LocateOpcodeHeader()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (RepositoryMarkers.All(marker => Directory.Exists(Path.Combine(current.FullName, marker))))
            {
                var candidate = Path.Combine([current.FullName, .. OpcodeHeaderRelativePath]);
                if (File.Exists(candidate))
                    return candidate;

                throw new FileNotFoundException("The VM opcode header was not found.", candidate);
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate the Caldril repository root from '{AppContext.BaseDirectory}'.");
    }
}
