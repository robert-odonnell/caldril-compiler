using System.Collections.Immutable;
using Caldril.Backend.Links;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Modules compiled from Caldril and kept under Fixtures/Caldril, because the compiler of that language is no
// longer in this repository: what another language's module says of a native interface or a provision, which
// TypeScript's must equal or a reader must refuse, and programs that do what TypeScript cannot say, such as
// capturing an object in another isolate. The source of each is in the test of the same name in
// robert-odonnell/caldril (tests/Caldril.TypeScript.Frontend.Tests). ServiceWire and UseServiceWire are TypeScript of this
// compiler from when it had the type Token<T>: the first exports such a token and a function that returns it.
internal static class CaldrilPrograms
{
    // Holds these modules, and the Std and the Prelude they were compiled against.
    internal static string Directory { get; } = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Caldril");

    internal static string PathOf(string name) => Path.Combine(Directory, name + ".rmod");

    internal static ModuleImage Read(string name) => ModuleReader.Read(File.ReadAllBytes(PathOf(name)));

    // A program that uses libraries this run compiled. Each module it references is pinned by its digest
    // (VM-LOAD-012), so the kept program is given the digests of the libraries it runs with, and of each class that it
    // imports from them the contract that they publish now: what a class exports for console.log is part of it.
    internal static ModuleImage Linked(string name, params LinkedModule[] libraries)
    {
        var image = Read(name);
        var digests = libraries.ToDictionary(static library => library.Identity.Value, static library => library.Digest);
        var pinned = image.References.Where(reference => digests.ContainsKey(reference.Identity.Value))
            .ToDictionary(static reference => reference.Ordinal, reference => digests[reference.Identity.Value]);
        Assert.Equal(libraries.Length, pinned.Count);
        var published = libraries.SelectMany(static library => library.Image.Contract.Types).ToDictionary(static type => type.Identity, static type => type.ContractFingerprint);
        return image with
        {
            Imports = [.. image.Imports.Select(import => import is ModuleImport.Type type && published.TryGetValue(type.TargetIdentity, out var contract)
                ? type with { ExpectedContractFingerprint = contract } : import)],
            DependencyDigests = [.. image.DependencyDigests.Select(digest =>
                pinned.TryGetValue(digest.Ordinal, out var current) ? digest with { Sha256 = [.. current] } : digest)],
        };
    }
}
