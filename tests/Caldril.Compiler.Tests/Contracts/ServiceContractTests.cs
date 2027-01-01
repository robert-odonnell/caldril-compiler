using System.Text.Json;
using Caldril.ServiceGen;

namespace Caldril.Compiler.Tests.Contracts;

// The service header and the .NET host bindings are
// generated from the neutral service contracts (CONTRACT-SERVICE-004) by
// Caldril.ServiceGen. This test runs the generator's emitters and fails when any
// checked-in output has drifted. Run with RILL_UPDATE_GENERATED=1 to rewrite.
public sealed class ServiceContractTests
{
    // spec: CONTRACT-SERVICE-004(6)
    [Fact]
    public void GeneratedServiceBindingsMatchTheContracts()
    {
        var root = RepositoryRoot();
        var contracts = LoadFromRepository(root);
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["components/caldril-vm/include/caldril/services.h"] = HeaderEmitter.Render(contracts),
        };
        foreach (var contract in contracts)
        {
            var relative = $"components/caldril-vm/hosting/dotnet/Caldril.Hosting/Services/{CSharpEmitter.FileName(contract)}";
            expected[relative] = CSharpEmitter.Render(contract);
        }

        var update = Environment.GetEnvironmentVariable("RILL_UPDATE_GENERATED") == "1";
        foreach (var (relative, content) in expected)
        {
            var path = Path.Combine(root, relative);
            if (update)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, content);
                continue;
            }
            Assert.True(File.Exists(path), $"{relative} is missing; run with RILL_UPDATE_GENERATED=1.");
            var actual = File.ReadAllText(path).ReplaceLineEndings("\n");
            Assert.True(
                actual == content,
                $"{relative} does not match caldril-contracts/services; run with RILL_UPDATE_GENERATED=1.");
        }
    }

    // spec: CONTRACT-SERVICE-004(1)
    [Fact]
    public void ServiceContractsMatchTheServiceKindsGrantsName()
    {
        var contracts = LoadFromRepository(RepositoryRoot());

        Assert.Equal(
            new[] { ("console", 1), ("fs", 2), ("clock", 3), ("args", 4) },
            contracts.Select(static contract => (contract.Service, contract.Kind)));
    }

    // Kinds 1 through 15 belong to this project and 16 upward to whichever
    // host defines them. The generator does not enforce the
    // split, because a third party validates its own contracts with the same
    // tool; this project's own contracts are held to it here.
    [Fact]
    public void ThisProjectsContractsStayInTheReservedRange()
    {
        var contracts = LoadFromRepository(RepositoryRoot());

        Assert.All(contracts, static contract => Assert.InRange(contract.Kind, 1, 15));
    }

    // The published schema is what a contract author's editor and any
    // third-party tooling read; the generator's own validator is what enforces
    // the rules. They can only drift on what a schema can state, so the two
    // lists a schema does state are compared here.
    // spec: CONTRACT-SERVICE-004(7)
    [Fact]
    public void ThePublishedSchemaAgreesWithTheValidator()
    {
        var schemaPath = Path.Combine(
            RepositoryRoot(), ContractsPath, ServiceContracts.SchemaFileName);
        Assert.True(File.Exists(schemaPath), $"{ServiceContracts.SchemaFileName} is missing.");

        using var schema = JsonDocument.Parse(File.ReadAllText(schemaPath));
        var field = schema.RootElement
            .GetProperty("$defs").GetProperty("fields")
            .GetProperty("items").GetProperty("properties");

        // A field's type is a pattern rather than an enum now that it may name
        // a record or wrap a list, so the scalars are read out of the pattern's
        // alternation. The last alternative is the record name's shape.
        var pattern = field.GetProperty("type").GetProperty("pattern").GetString()!;
        var alternation = pattern[(pattern.IndexOf('(', pattern.IndexOf(')', StringComparison.Ordinal)) + 1)..];
        alternation = alternation[..alternation.IndexOf(')', StringComparison.Ordinal)];
        Assert.Equal(
            ServiceContracts.FieldTypes,
            alternation.Split('|')[..^1]);
        Assert.Contains("list<", pattern, StringComparison.Ordinal);

        var rights = schema.RootElement
            .GetProperty("properties").GetProperty("operations")
            .GetProperty("items").GetProperty("properties")
            .GetProperty("rights").GetProperty("items").GetProperty("enum");
        Assert.Equal(
            ServiceContracts.RightNames,
            rights.EnumerateArray().Select(static value => value.GetString()!).ToArray());
    }

    // f32 and f64 are fixed-width wire fields like i32 and i64 (CONTRACT-SERVICE-004).
    // No shipped contract uses one yet, so cover them here.
    // spec: CONTRACT-SERVICE-004(2)
    [Fact]
    public void FloatFieldsRenderInContractOrder()
    {
        var contract = Sensor([
            new ServiceOperation(
                "calibrate",
                1,
                ["invoke"],
                [
                    new ServiceField("channel", "i32"),
                    new ServiceField("scale", "f32"),
                    new ServiceField("offset", "f64")
                ],
                []),
            new ServiceOperation("read", 2, ["read"], [], [new ServiceField("value", "f64")])
        ]);
        ServiceContracts.Validate(contract);

        var rendered = CSharpEmitter.Render(contract);

        AssertInOrder(rendered,
            "var channel = reader.ReadInt32();", "var scale = reader.ReadSingle();", "var offset = reader.ReadDouble();");
        Assert.Contains("writer.WriteDouble(result);", rendered, StringComparison.Ordinal);
    }

    // A variable field carries its own length (CONTRACT-SERVICE-004), so it may
    // sit anywhere among the fields.
    // spec: CONTRACT-SERVICE-004(2), CONTRACT-SERVICE-004(3)
    [Fact]
    public void AVariableFieldNeedNotComeLast()
    {
        var contract = Sensor([
            new ServiceOperation(
                "put",
                1,
                ["write"],
                [
                    new ServiceField("mode", "i32"),
                    new ServiceField("path", "string"),
                    new ServiceField("flags", "i32")
                ],
                [])
        ]);
        ServiceContracts.Validate(contract);

        AssertInOrder(CSharpEmitter.Render(contract),
            "var mode = reader.ReadInt32();", "var path = reader.ReadString();", "var flags = reader.ReadInt32();");
    }

    // The .NET side: an interface a host implements, a dispatcher that decodes
    // before it awaits, and a stub for running a program with no service.
    // spec: CONTRACT-SERVICE-004(6)
    [Fact]
    public void TheCSharpEmitterRendersAnAsyncInterfaceAndADispatcher()
    {
        var contract = Sensor([
            new ServiceOperation(
                "calibrate", 1, ["invoke"], [new ServiceField("channel", "i32")], []),
            new ServiceOperation("label", 2, ["read"], [], [new ServiceField("name", "string")])
        ]);
        ServiceContracts.Validate(contract);

        var rendered = CSharpEmitter.Render(contract);

        // Nothing is offered synchronously: on_request runs on an isolate
        // thread and must not block.
        Assert.Contains(
            "ValueTask CalibrateAsync(int channel, CancellationToken cancellationToken);",
            rendered,
            StringComparison.Ordinal);
        Assert.Contains(
            "ValueTask<string> LabelAsync(CancellationToken cancellationToken);",
            rendered,
            StringComparison.Ordinal);
        // The request is decoded into managed values before the first await.
        Assert.Contains("var reader = new ServiceReader(request);", rendered, StringComparison.Ordinal);
        Assert.Contains("var channel = reader.ReadInt32();", rendered, StringComparison.Ordinal);
        Assert.Contains("writer.WriteString(result);", rendered, StringComparison.Ordinal);
        // A managed exception escaping the callback would end the process, so
        // the dispatcher names an answer for everything.
        Assert.Contains("catch (ServiceErrorException failure)", rendered, StringComparison.Ordinal);
        Assert.Contains("catch (Exception)", rendered, StringComparison.Ordinal);
        Assert.Contains("public const int Unhandled = ServiceErrors.Unhandled;", rendered, StringComparison.Ordinal);
        // The contract travels with the dispatcher, because registering is
        // what needs it.
        Assert.Contains("public ServiceContractDescriptor Contract { get; }", rendered, StringComparison.Ordinal);
        Assert.Contains("public class SensorServiceStub : ISensorService", rendered, StringComparison.Ordinal);
    }

    // spec: CONTRACT-SERVICE-004
    [Fact]
    public void AnUnknownFieldTypeIsRejected()
    {
        var contract = Sensor([
            new ServiceOperation("send", 1, ["invoke"], [new ServiceField("value", "f16")], [])
        ]);

        var failure = Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(contract));
        Assert.Contains("unknown field type f16", failure.Message, StringComparison.Ordinal);
    }

    // Unhandled is the answer a generated dispatcher gives when an operation
    // throws something the contract does not name, so a contract may spend
    // neither the name nor the code.
    [Fact]
    public void TheReservedUnhandledErrorCannotBeRedefined()
    {
        var byName = Sensor(
            [new ServiceOperation("send", 1, ["invoke"], [], [])],
            [new ServiceError("Unhandled", 1)]);
        Assert.Contains(
            "Unhandled is reserved",
            Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(byName)).Message,
            StringComparison.Ordinal);

        var byCode = Sensor(
            [new ServiceOperation("send", 1, ["invoke"], [], [])],
            [new ServiceError("Exploded", int.MaxValue)]);
        Assert.Contains(
            "is reserved for Unhandled",
            Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(byCode)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TwoOperationsCannotShareANumber()
    {
        var contract = Sensor([
            new ServiceOperation("send", 1, ["invoke"], [], []),
            new ServiceOperation("recv", 1, ["invoke"], [], [])
        ]);

        Assert.Contains(
            "operation numbers must be unique",
            Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(contract)).Message,
            StringComparison.Ordinal);
    }

    private static void AssertInOrder(string text, params string[] parts)
    {
        var from = 0;
        foreach (var part in parts)
        {
            var at = text.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{part}' is missing or out of order in:\n{text}");
            from = at + part.Length;
        }
    }

    private static ServiceContract Sensor(
        IReadOnlyList<ServiceOperation> operations,
        IReadOnlyList<ServiceError>? errors = null) =>
        new("sensor", "SensorService", 9, 1, errors ?? [new ServiceError("BadRequest", 1)], operations);

    // Where caldril-system mounts the contracts component.
    private const string ContractsPath = "components/caldril-contracts/services";

    private static IReadOnlyList<ServiceContract> LoadFromRepository(string root) =>
        ServiceContracts.Load(Path.Combine(root, ContractsPath));

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, ContractsPath)))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("caldril-system root with components/caldril-contracts/services not found");
    }
}
