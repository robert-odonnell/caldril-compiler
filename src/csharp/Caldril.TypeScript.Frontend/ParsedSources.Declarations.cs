using System.Collections.Immutable;
using System.IO.Compression;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;

namespace Caldril.TypeScript.Frontend;

internal sealed partial class ParsedSources
{
    // spec: CMP-HIL-001(5). The build runs the same parser on the
    // checked declarations. Never save a recovered or incomplete file.
    internal static void WriteLibrary(Stream output, ImmutableArray<TypeScriptSourceFile> library, string digest)
    {
        using var compressed = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true);
        using var writer = new BinaryWriter(new BufferedStream(compressed, 65536));
        writer.Write(typeof(ParsedSources).Module.ModuleVersionId.ToByteArray());
        writer.Write(digest);
        writer.Write(library.Length);
        foreach (var input in library)
        {
            var source = input.WithoutLeadingBom();
            var part = ParseFile(source, 0, Hil.HilCompiler.Ordinary, asWritten: true);
            if (part.File == null || part.Tree == null || !part.Diagnostics.Freeze().Items.IsEmpty)
                throw new InvalidDataException($"Failed to parse {input.Path}.");
            writer.Write(input.Path);
            writer.Write(part.TokenStarts.Length);
            foreach (var start in part.TokenStarts) writer.Write(start);
            Node.WriteDeclarations(writer, part.File);
        }
    }

    // spec: CMP-DRIVER-008(4). Read and bind inside the compilation
    // budget. Only the tool's own resource can supply these trees.
    internal static void ReadLibrary(Stream input, ImmutableArray<TypeScriptSourceFile> library, string digest)
    {
        if (library.All(file => Libraries.ContainsKey((file.Path, file.WithoutLeadingBom().Text)))) return;
        using var compressed = new DeflateStream(input, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new BinaryReader(new BufferedStream(compressed, 65536));
        if (new Guid(reader.ReadBytes(16)) != typeof(ParsedSources).Module.ModuleVersionId ||
            reader.ReadString() != digest || reader.ReadInt32() != library.Length)
            throw new InvalidDataException("Declaration trees do not match this compiler.");
        foreach (var file in library)
        {
            CompilationBudget.Checkpoint();
            var source = file.WithoutLeadingBom();
            if (reader.ReadString() != source.Path) throw new InvalidDataException("Declaration order changed.");
            var starts = ImmutableArray.CreateBuilder<int>(reader.ReadInt32());
            while (starts.Count < starts.Capacity) starts.Add(reader.ReadInt32());
            var tree = Node.ReadDeclarations(reader, source);
            var part = new ParsedFile(source, new SourceId(1), new DiagnosticBag(int.MaxValue),
                null, tree, starts.MoveToImmutable()) { HadTree = true };
            Binder.BindSourceFile(tree);
            new Node.BoundNodes().Pack(tree);
            Libraries.TryAdd((source.Path, source.Text), new Lazy<ParsedFile>(part));
        }
    }
}
