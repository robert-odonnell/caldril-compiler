using System.Reflection;
using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Use the checker's interned types without parsing, binding or compiling a program.
[Trait("Area", "FrontendRecipes")]
public sealed class LiteralAndIterationTests
{
    private readonly Checker checker = new([], new CompilerOptions { Strict = true });

    private TemplateLiteralType Target(string separator) =>
        checker.GetTemplateLiteralType(["<", separator, ">"], [checker.StringType, checker.StringType]).AsTemplateLiteralType();

    [Theory]
    [InlineData("<left.right.more>", ".", "left", "right.more")]
    [InlineData("<::>", "::", "", "")]
    [InlineData("<😀x>", "", "😀", "x")]
    [InlineData("<a>", "", "a", "")]
    public void MatchUsesFirstDelimiterOrOneCodePoint(string text, string separator, string first, string second)
    {
        var matches = checker.InferTypesFromTemplateLiteralType(checker.GetStringLiteralType(text), Target(separator), checker.CompareTypesAssignable);
        Assert.NotNull(matches);
        Assert.Equal([checker.GetStringLiteralType(first), checker.GetStringLiteralType(second)], matches);
    }

    [Theory]
    [InlineData("a.b>", ".")]
    [InlineData("<a.b", ".")]
    [InlineData("<ab>", ".")]
    [InlineData("<>", "")]
    public void UnmatchedPartsFail(string text, string separator) =>
        Assert.Null(checker.InferTypesFromTemplateLiteralType(checker.GetStringLiteralType(text), Target(separator), checker.CompareTypesAssignable));

    [Fact]
    public void MatchesCrossingPlaceholdersPreserveTheirTypes()
    {
        var source = checker.GetTemplateLiteralType(["<<", ">.<", "-", ">>"], [checker.StringType, checker.NumberType, checker.NumberType]);
        var matches = checker.InferTypesFromTemplateLiteralType(source, Target("."), checker.CompareTypesAssignable);
        Assert.NotNull(matches);
        Assert.Equal([
            checker.GetTemplateLiteralType(["<", ">"], [checker.StringType]),
            checker.GetTemplateLiteralType(["<", "-", ">"], [checker.NumberType, checker.NumberType]),
        ], matches);
    }

    [Fact]
    public void AdjacentCapturesCanConsumeASourcePlaceholder()
    {
        var source = checker.GetTemplateLiteralType(["<", "tail>"], [checker.NumberType]);
        var matches = checker.InferTypesFromTemplateLiteralType(source, Target(""), checker.CompareTypesAssignable);
        Assert.NotNull(matches);
        Assert.Equal([checker.GetTemplateLiteralType(["", ""], [checker.NumberType]), checker.GetStringLiteralType("tail")], matches);
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("-0", "0")]
    [InlineData("0012", "12")]
    [InlineData("-123456789012345678901234567890", "-123456789012345678901234567890")]
    [InlineData("0x00FF", "255")]
    [InlineData("-0B0011", "-3")]
    [InlineData("-0o010", "-8")]
    public void BigIntConversionNormalizesTheValueIndependentlyOfValidation(string text, string expected)
    {
        var value = checker.ParseBigIntLiteralType(text);
        Assert.Equal(expected, Checker.GetBigIntLiteralValue(value).ToString());
        Assert.Same(value, checker.ParseBigIntLiteralType(expected));
    }

    [Theory]
    [InlineData("0012", false)]
    [InlineData("+1", false)]
    [InlineData("1_000", false)]
    [InlineData("-12", true)]
    [InlineData("0xFF", true)]
    [InlineData("-0B11", true)]
    public void BigIntPlaceholderChecksTheSpellingBeforeConversion(string text, bool expected)
    {
        var target = checker.GetTemplateLiteralType(["<", ">"], [checker.BigintType]).AsTemplateLiteralType();
        Assert.Equal(expected, checker.IsTypeMatchedByTemplateLiteralType(checker.GetStringLiteralType($"<{text}>"), target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheRequestedProtocolAndSharedImplementationsUseTheFastPath(bool iterator)
    {
        var primary = new InterfaceType();
        var other = new InterfaceType();
        var shared = new InterfaceType();
        var iterableIterator = new InterfaceType();
        var generator = new InterfaceType();
        var builtin = new InterfaceType();
        var resolver = new IterationTypesResolver
        {
            IteratorSymbolName = "iterator",
            GetGlobalIteratorType = () => iterator ? primary : throw new InvalidOperationException(),
            GetGlobalIterableType = () => iterator ? throw new InvalidOperationException() : primary,
            GetGlobalIterableTypeChecked = () => throw new InvalidOperationException(),
            GetGlobalIterableIteratorType = () => iterableIterator,
            GetGlobalIterableIteratorTypeChecked = () => throw new InvalidOperationException(),
            GetGlobalIteratorObjectType = () => shared,
            GetGlobalGeneratorType = () => generator,
            GetGlobalBuiltinIteratorTypes = () => [builtin],
            // Like async iteration, resolve yield and return values but leave next alone.
            ResolveIterationType = (type, _) => type == checker.StringType ? checker.NumberType : type,
            MustHaveANextMethodDiagnostic = Diagnostic.An_iterator_must_have_a_next_method,
            MustBeAMethodDiagnostic = Diagnostic.The_0_property_of_an_iterator_must_be_a_method,
            MustHaveAValueDiagnostic = Diagnostic.The_type_returned_by_the_0_method_of_an_iterator_must_have_a_value_property,
        };

        IterationTypes Read(CheckerType target, params List<CheckerType> arguments) =>
            checker.GetIterationTypesFast(new TypeReference
            {
                Flags = TypeFlags.Object,
                ObjectFlags = ObjectFlags.Reference,
                TargetType = target,
                ResolvedTypeArguments = arguments,
            }, resolver, iterator);

        foreach (var target in new[] { primary, shared, iterableIterator, generator })
            Assert.Equal(new IterationTypes(checker.NumberType, checker.NumberType, checker.StringType),
                Read(target, checker.StringType, checker.StringType, checker.StringType));
        Assert.Equal(new IterationTypes(checker.NumberType, checker.UndefinedType, checker.UnknownType), Read(builtin, checker.StringType));
        Assert.False(Read(other).HasTypes());
    }

    [Fact]
    public void MatchingDoesNotDependOnTheConcreteCollectionOverload()
    {
        // A second overload for List<Type> once silently took over both callers.
        var methods = typeof(Checker).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.Single(methods, method => method.Name == "InferFromLiteralPartsToTemplateLiteral");
    }
}
