using Caldril.ServiceGen;

namespace Caldril.Compiler.Tests.Contracts;

// A field may be a record or a list of one (CONTRACT-SERVICE-004). The rule is
// the one the message already followed, said again one level down: a record is
// its fields in declaration order with nothing around them, and a list is a
// count and then that many elements.
//
// These tests use a contract of their own rather than one of the four this
// repository ships, because what the shipped contracts prove is that the
// scalar-only path did not move.
public sealed class CompositeFieldTests
{
    private static ServiceContract Shapes(
        IReadOnlyList<ServiceRecord>? types = null,
        IReadOnlyList<ServiceField>? request = null) =>
        new(
            "shapes",
            "ShapesService",
            200,
            1,
            [new ServiceError("BadRequest", 1)],
            [
                new ServiceOperation(
                    "addFeature",
                    1,
                    ["write"],
                    request ?? [new ServiceField("feature", "Feature")],
                    [new ServiceField("result", "i64")])
            ])
        {
            Types = types ??
            [
                new ServiceRecord("Point", [new ServiceField("x", "f64"), new ServiceField("y", "f64")]),
                new ServiceRecord(
                    "Feature",
                    [
                        new ServiceField("id", "string"),
                        new ServiceField("outline", "list<Point>")
                    ])
            ]
        };

    // spec: CONTRACT-SERVICE-004(12), CONTRACT-SERVICE-004(13)
    [Fact]
    public void ATypeExpressionSaysAScalarARecordOrAListOfEither()
    {
        Assert.Equal(new WireType.Scalar("f64"), WireType.Parse("f64"));
        Assert.Equal(new WireType.Record("Point"), WireType.Parse("Point"));
        Assert.Equal(new WireType.List(new WireType.Record("Point")), WireType.Parse("list<Point>"));
        Assert.Equal(
            new WireType.List(new WireType.List(new WireType.Scalar("string"))),
            WireType.Parse("list<list<string>>"));
        Assert.Throws<InvalidDataException>(static () => WireType.Parse("map<string, i32>"));
    }

    // spec: CONTRACT-SERVICE-004(13)
    [Fact]
    public void ARecordOfFixedScalarsIsItselfFixedWidth()
    {
        var types = ServiceContracts.TypeTable(Shapes());

        // Two f64 and nothing that carries a length, so an offset past a Point
        // is still a constant the generator can compute.
        Assert.True(ServiceContracts.IsFixedWidth(WireType.Parse("Point"), types));
        Assert.Equal(16, ServiceContracts.WidthOf(WireType.Parse("Point"), types));

        // A string inside it, and a list whatever is inside it, are not.
        Assert.False(ServiceContracts.IsFixedWidth(WireType.Parse("Feature"), types));
        Assert.False(ServiceContracts.IsFixedWidth(WireType.Parse("list<Point>"), types));
    }

    // spec: CONTRACT-SERVICE-004(14)
    [Fact]
    public void ARecordThatContainsItselfIsRejected()
    {
        var contract = Shapes(types:
        [
            new ServiceRecord("Node", [new ServiceField("child", "Node")])
        ], request: [new ServiceField("node", "Node")]);

        var error = Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(contract));
        Assert.Contains("contains itself", error.Message, StringComparison.Ordinal);
    }

    // spec: CONTRACT-SERVICE-004(14)
    [Fact]
    public void ARecordThatContainsItselfThroughAListIsAlsoRejected()
    {
        // A list of T still contains a T, so the cycle is the same cycle.
        var contract = Shapes(types:
        [
            new ServiceRecord("Branch", [new ServiceField("children", "list<Branch>")])
        ], request: [new ServiceField("branch", "Branch")]);

        Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(contract));
    }

    // spec: CONTRACT-SERVICE-004(12)
    [Fact]
    public void AFieldNamingARecordTheContractDoesNotDeclareIsRejected()
    {
        var contract = Shapes(request: [new ServiceField("frame", "Frame")]);

        var error = Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(contract));
        Assert.Contains("does not declare", error.Message, StringComparison.Ordinal);
    }

    // spec: CONTRACT-SERVICE-004(12)
    [Fact]
    public void NestingStopsAtTheDeclaredLimit()
    {
        var contract = Shapes(request: [new ServiceField("deep", "list<list<list<list<i32>>>>")]);

        var error = Assert.Throws<InvalidDataException>(() => ServiceContracts.Validate(contract));
        Assert.Contains("the limit is", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AContractWithNoRecordTypesValidatesExactlyAsBefore()
    {
        // The shipped contracts declare none, and this is the rule that keeps
        // them meaning what they meant.
        var contract = Shapes(types: [], request: [new ServiceField("document", "i64")]);
        ServiceContracts.Validate(contract);
    }

    [Fact]
    public void AListOnlyContractAlsoGetsACodec()
    {
        var contract = Shapes(types: [], request: [new ServiceField("rows", "list<list<i32>>")]);
        Assert.Contains("public static IReadOnlyList<IReadOnlyList<int>> ReadI32ListList(", CSharpEmitter.Render(contract), StringComparison.Ordinal);
    }

    // spec: CONTRACT-SERVICE-004(6)
    [Fact]
    public void TheCSharpHostGetsARecordTypeAndACodecForIt()
    {
        var text = CSharpEmitter.Render(Shapes());

        Assert.Contains("public sealed record Point(double X, double Y);", text, StringComparison.Ordinal);
        Assert.Contains(
            "public sealed record Feature(string Id, IReadOnlyList<Point> Outline);",
            text,
            StringComparison.Ordinal);
        // The codec reads a record's fields in declaration order, which for a
        // C# constructor call is the order its arguments are evaluated in.
        Assert.Contains(
            "public static Point ReadPoint(ref ServiceReader reader) =>\n        new(reader.ReadDouble(), reader.ReadDouble());",
            text,
            StringComparison.Ordinal);
        Assert.Contains("using System.Collections.Generic;", text, StringComparison.Ordinal);
    }

    // spec: CONTRACT-SERVICE-004(6)
    [Fact]
    public void AStubAnswersARecordResponseWithTheEmptyRecord()
    {
        var contract = Shapes() with
        {
            Operations =
            [
                new ServiceOperation(
                    "pointOf", 1, ["read"],
                    [new ServiceField("document", "i64")],
                    [new ServiceField("result", "Point")])
            ]
        };

        // A stub exists so a program runs with nothing behind the service. A
        // record has an empty value too: the one whose every field is empty.
        Assert.Contains(
            "ValueTask.FromResult<Point>(new Point(0d, 0d))",
            CSharpEmitter.Render(contract),
            StringComparison.Ordinal);
    }
}
