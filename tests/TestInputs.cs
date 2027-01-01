using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace Caldril.Tests;

// What a run of the tests depends on, as one digest for each test class, so that a pass can be recorded and found
// again from any worktree (TestGate).
//
// The inputs are read from what the run executes, not from the checkout's sources, which may be newer than the
// build: each assembly's PDB names every source file it was compiled from with that file's hash. To those are added
// the embedded resources, the files beside the test assembly, the data the tests read in place, and the VM's tools.
//
// A test class's own file belongs to that class alone. Every other input counts for every class of the assembly.
internal sealed class TestInputs
{
    // What tests read in place from the checkout, beside their own project's files.
    private static readonly string[] Data =
    [
        "components/caldril-compiler/grammar",
        "components/caldril-compiler/src/csharp/Caldril.TypeScript.Frontend/docs",
        "components/caldril-compiler/src/csharp/Caldril.TypeScript.Runtime/Library",
        "components/caldril-contracts",
        "components/caldril-vm/include",
        "components/caldril-vm/src/runtime/vm/vm_opcodes.h",
        "components/caldril-vm/tests/portable/proofs",
        "eng/fixtures",
        "engineering/typescript-evolution/phase-2-capture-study/data/probes",
        "examples",
        "spec/60-contracts-and-host-profiles",
    ];

    private readonly SortedDictionary<string, string> inputs = new(StringComparer.Ordinal);
    private readonly string testSources;

    internal List<string> Notices { get; } = [];

    private TestInputs(string root, string assembly)
    {
        var output = AppContext.BaseDirectory;
        testSources = $"components/caldril-compiler/tests/{assembly}/";

        foreach (var path in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(output, path).Replace('\\', '/');
            switch (Path.GetExtension(path))
            {
                case ".pdb":
                    break;
                // A list of the checkout's paths that the test SDK writes.
                case var _ when Path.GetFileName(path).StartsWith(".msCoverage", StringComparison.Ordinal):
                    break;
                case ".dll" when File.Exists(Path.ChangeExtension(path, ".pdb")):
                    ReadAssembly(root, path);
                    break;
                case ".dll":
                case ".so":
                case ".json":
                    inputs["output/" + name] = Hash(File.ReadAllBytes(path));
                    break;
                default:
                    // The apphosts have no extension and follow from the assemblies.
                    if (name.Contains('/', StringComparison.Ordinal) || Path.HasExtension(path))
                        inputs["output/" + name] = Hash(File.ReadAllBytes(path));
                    break;
            }
        }
        foreach (var directory in Data.Prepend(testSources.TrimEnd('/')))
            ReadData(root, directory);
        var (tools, notice) = VmTools.Choose(root);
        if (notice is not null)
            Notices.Add(notice);
        foreach (var name in VmTools.Names.Where(name => File.Exists(Path.Combine(tools, name))))
            inputs["vm/" + name] = Hash(File.ReadAllBytes(Path.Combine(tools, name)));
        if (Environment.GetEnvironmentVariable("CALDRIL_RUN_PATH") is { Length: > 0 } configured && File.Exists(configured))
        {
            inputs["vm/" + VmTools.Names[0]] = Hash(File.ReadAllBytes(configured));
            Notices.Clear();
        }
    }

    // The digests for this test assembly, or null when it does not run from a caldril-system checkout.
    internal static TestInputs? Read(string assembly)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "components", "caldril-compiler")) && Directory.Exists(Path.Combine(directory.FullName, "spec")))
                return new(directory.FullName, assembly);
        }
        return null;
    }

    internal string DigestFor(string testClass)
    {
        var text = new StringBuilder();
        foreach (var (path, hash) in inputs)
        {
            if (IsAnotherClassesFile(path, testClass))
                continue;
            if (path.StartsWith(testSources, StringComparison.Ordinal) && !CorpusClasses.Any(name => testClass.EndsWith(name, StringComparison.Ordinal)) &&
                CorpusData.Any(directory => path.AsSpan(testSources.Length).StartsWith(directory, StringComparison.Ordinal)))
                continue;
            text.Append(path).Append('\0').Append(hash).Append('\n');
        }
        return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }

    // FooTests.cs, and FooTests.Part.cs, hold the class FooTests and nothing another class uses.
    private bool IsAnotherClassesFile(string path, string testClass)
    {
        if (!path.StartsWith(testSources, StringComparison.Ordinal))
            return false;
        var name = path[(path.LastIndexOf('/') + 1)..].Split('.')[0];
        return path.EndsWith(".cs", StringComparison.Ordinal) && name.EndsWith("Tests", StringComparison.Ordinal) &&
            !testClass.EndsWith("." + name, StringComparison.Ordinal) && !SharedTestFiles.Contains(name);
    }

    // The programs of the corpora belong to the classes that run them.
    private static readonly string[] CorpusData = ["Baseline/", "Exercism/", "HostPrograms/", "Programs/"];
    private static readonly string[] CorpusClasses = ["CorpusTests", "CoverageBaselineTests", "CompilationDriftTests"];

    // Test classes that other classes take a constant or a helper from.
    private static readonly HashSet<string> SharedTestFiles = new(StringComparer.Ordinal) { "CompilerExecutionTests", "ProgramCorpusTests" };

    private void ReadAssembly(string root, string path)
    {
        using var image = new PEReader(File.OpenRead(path));
        var assembly = Path.GetFileNameWithoutExtension(path);
        if (image.PEHeaders.CorHeader?.ResourcesDirectory is { Size: > 0 } resources)
            inputs[$"resources/{assembly}"] = Hash(image.GetSectionData(resources.RelativeVirtualAddress).GetContent(0, resources.Size).AsSpan());
        using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(path, ".pdb")));
        var reader = provider.GetMetadataReader();
        foreach (var handle in reader.Documents)
        {
            var document = reader.GetDocument(handle);
            var name = reader.GetString(document.Name).Replace('\\', '/');
            // These carry the commit's id and nothing a test sees.
            if (name.EndsWith(".AssemblyInfo.cs", StringComparison.Ordinal) || name.EndsWith(".AssemblyAttributes.cs", StringComparison.Ordinal))
                continue;
            name = Path.IsPathRooted(name) ? Path.GetRelativePath(root, name).Replace('\\', '/') : name;
            inputs[name.StartsWith("components/", StringComparison.Ordinal) ? name : $"{assembly}/{name}"] = Convert.ToHexString(reader.GetBlobBytes(document.Hash));
        }
    }

    private void ReadData(string root, string directory)
    {
        var full = Path.Combine(root, directory);
        if (File.Exists(full))
            inputs[directory] = Hash(File.ReadAllBytes(full));
        if (!Directory.Exists(full))
            return;
        var pending = new Stack<string>([full]);
        while (pending.TryPop(out var current))
        {
            foreach (var child in Directory.EnumerateDirectories(current))
                if (Path.GetFileName(child) is not ("bin" or "obj" or ".git" or "out" or "node_modules"))
                    pending.Push(child);
            foreach (var file in Directory.EnumerateFiles(current))
                if (Path.GetExtension(file) != ".cs" && Path.GetFileName(file) != ".git")
                    inputs[Path.GetRelativePath(root, file).Replace('\\', '/')] = Hash(File.ReadAllBytes(file));
        }
    }

    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..32];
}
