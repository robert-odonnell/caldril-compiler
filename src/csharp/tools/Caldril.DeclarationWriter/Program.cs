using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend;

// spec: CMP-HIL-001(5). A partial build must not leave a usable file.
var library = Declarations.Load(args[0]);
// spec: CMP-HIL-001(5). Ship exactly the input to the pinned digest.
if (args is [_, var output, "--pack"])
{
    using var pack = File.Create(output);
    Declarations.WritePack(library, pack.Write);
    return;
}

using var data = new MemoryStream();
ParsedSources.WriteLibrary(data, library, Declarations.Expected);
data.Position = 0;
ParsedSources.ReadLibrary(data, library, Declarations.Expected);
File.WriteAllBytes(args[1], data.ToArray());
