using System.Text.RegularExpressions;

namespace Caldril.Compiler.Tests.Contracts;

// The assembler and VM must agree on every trap name and ordinal.
public sealed partial class TrapCodeParityTests
{
    // spec: VM-TRAP-001(8), VM-TRAP-001(10)
    [Fact]
    public void TheVmAndAssemblerTrapCatalogsAreEqual()
    {
        var vm = ReadVmCatalog();
        var assembler = Enum.GetValues<Caldril.Bytecode.TrapCode>()
            .Select(static code => ((int)code, code.ToString()))
            .ToArray();
        Assert.Equal(34, vm.Length);
        Assert.Equal((31, "ProgramCode"), vm[^3]);
        Assert.Equal((32, "FloatingPointEnvironment"), vm[^2]);
        Assert.Equal((33, "ProviderNotFound"), vm[^1]);
        Assert.Equal(vm, assembler);
    }

    private static (int, string)[] ReadVmCatalog()
    {
        var header = Path.Combine(RepositoryRoot(), "components", "caldril-vm", "src", "common", "base", "trap_code.h");
        var text = File.ReadAllText(header);
        var body = text[text.IndexOf("enum class TrapCode", StringComparison.Ordinal)..];
        body = body[(body.IndexOf('{') + 1)..body.IndexOf("};", StringComparison.Ordinal)];
        var result = new List<(int, string)>();
        foreach (var line in body.Split('\n'))
        {
            var code = line.Split("//", 2)[0];
            var match = Member().Match(code);
            if (!match.Success)
                continue;
            var ordinal = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) : result.Count;
            result.Add((ordinal, match.Groups[1].Value));
        }
        return [.. result];
    }

    [GeneratedRegex(@"^\s*([A-Za-z]+)\s*(?:=\s*(\d+))?\s*,?\s*$")]
    private static partial Regex Member();

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "components", "caldril-vm", "src", "common", "base", "trap_code.h")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("repository root with components/caldril-vm/src/common/base/trap_code.h not found");
    }
}
