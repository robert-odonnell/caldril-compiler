using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class DeclarationTests
{
    // spec: CMP-HIL-001(5)
    [Fact]
    public void TheBrowserPackContainsExactlyTheCheckedLibrary()
    {
        var files = Declarations.Load(Path.Combine(AppContext.BaseDirectory, "typescript"));
        using var pack = new MemoryStream();
        Declarations.WritePack(files, pack.Write);
        var bytes = pack.ToArray();
        Assert.Equal(files.ToArray(), Declarations.Unpack(bytes).ToArray());
        Assert.Throws<InvalidDataException>(() => Declarations.Unpack(bytes.AsSpan(0, bytes.Length - 1)));
        bytes[0] ^= 1;
        Assert.Throws<InvalidDataException>(() => Declarations.Unpack(bytes));
    }

    // spec: CMP-HIL-001(5)
    [Fact]
    public void TheStandardDeclarationsTravelWithTheTool()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "typescript");
        var declarations = Declarations.Load(directory);
        Assert.Equal(100, declarations.Length);
        Assert.Equal("lib.esnext.full.d.ts", declarations[^1].Path);
        var scratch = Directory.CreateTempSubdirectory();
        try
        {
            Assert.Throws<FileNotFoundException>(() => Declarations.Load(scratch.FullName));
            File.WriteAllText(Path.Combine(scratch.FullName, declarations[^1].Path), "interface Object {}");
            Assert.Throws<InvalidDataException>(() => Declarations.Load(scratch.FullName));
            foreach (var file in declarations)
                File.WriteAllText(Path.Combine(scratch.FullName, file.Path), file.Text);
            Assert.Equal(declarations, Declarations.Load(scratch.FullName));
            var large = Path.Combine(scratch.FullName, "lib.dom.d.ts");
            var text = File.ReadAllText(large);
            File.WriteAllText(large, text[..^1]);
            Assert.Throws<InvalidDataException>(() => Declarations.Load(scratch.FullName));
            File.WriteAllText(large, text + " ");
            Assert.Throws<InvalidDataException>(() => Declarations.Load(scratch.FullName));
        }
        finally { scratch.Delete(recursive: true); }
    }
}
