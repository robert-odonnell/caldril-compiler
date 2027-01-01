using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private string SourceName(string file, string name)
    {
        if (project?.Link == null) return name;
        if (name.Length > file.Length && name[file.Length] == '/' && name.StartsWith(file, StringComparison.Ordinal))
            return name[(file.Length + 1)..];
        foreach (var unit in project.Link.Libraries)
        {
            var prefix = unit.Code.Name + "/";
            if (file.StartsWith(prefix, StringComparison.Ordinal) && name.StartsWith(prefix, StringComparison.Ordinal))
                return name[prefix.Length..];
        }
        return name;
    }

    private int publishedInterfaceCount;

    private void PrepareExports()
    {
        if (project == null) return;
        foreach (var (code, _) in project.Functions) IndexOf(code);
        PrepareProviders(project);
        publishedInterfaceCount = serviceInterfaces.Count;
    }

    // spec: CMP-TOKEN-004(3). Only the host surface and provider witnesses
    // cross the image boundary. Other calls are ordinary local HIL calls.
    private IrExports? Publish()
    {
        if (project == null || project.Functions.Count == 0 && project.Symbols.Count == 0 && publishedClasses.Count == 0) return null;
        var published = ImmutableArray.CreateBuilder<int>();
        foreach (var (code, name) in project.Functions)
        {
            current = (code.At, null);
            var index = IndexOf(code);
            var function = functions[index]!;
            if (function.Kind != IrFunctionKind.Free)
                throw new NotYetException($"a host entry that captures its environment ({name})");
            functions[index] = function with { Name = name };
            published.Add(index);
        }
        current = default;
        return new IrExports(published.ToImmutable(), [], [.. publishedClasses])
        {
            Interfaces = [.. Enumerable.Range(0, publishedInterfaceCount)],
            Tokens = [.. project.Symbols.Select(symbol => symbol.Identity)],
        };
    }
}
