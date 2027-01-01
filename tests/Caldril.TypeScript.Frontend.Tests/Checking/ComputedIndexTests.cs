using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

[Trait("Area", "FrontendRecipes")]
public sealed class ComputedIndexTests
{
    private readonly Checker checker = new([], new CompilerOptions { Strict = true });

    [Fact]
    public void KeysUseOneDomainInTheOriginalAssignabilityOrder()
    {
        Assert.Equal(TypeFlags.Number, checker.ComputedIndexKind(checker.NumberType));
        Assert.Equal(TypeFlags.ESSymbol, checker.ComputedIndexKind(checker.EsSymbolType));
        Assert.Equal(TypeFlags.String, checker.ComputedIndexKind(checker.StringType));
        Assert.Equal(TypeFlags.String, checker.ComputedIndexKind(checker.GetUnionType([checker.StringType, checker.NumberType])));
        Assert.Equal(TypeFlags.Number, checker.ComputedIndexKind(checker.AnyType));
        Assert.Equal(TypeFlags.None, checker.ComputedIndexKind(checker.BooleanType));
        Assert.Equal(TypeFlags.None, checker.ComputedIndexKind(checker.UnknownType));
    }

    [Fact]
    public void EachKeyHasItsOwnWritabilityAndEmptyValue()
    {
        var indexes = new List<IndexInfo>();
        checker.AppendComputedIndexes(indexes, [], TypeFlags.ESSymbol | TypeFlags.String | TypeFlags.Number, TypeFlags.Number);
        Assert.Equal([checker.StringType, checker.NumberType, checker.EsSymbolType], indexes.Select(i => i.KeyType));
        Assert.Equal([true, false, true], indexes.Select(i => i.IsReadonly));
        Assert.All(indexes, i => Assert.Same(checker.UndefinedType, i.ValueType));
    }

    [Fact]
    public void ExplicitSignaturesWinEvenWhenTheComputedKeyIsWritable()
    {
        var signature = new IndexInfo(checker.EsSymbolType, checker.NumberType, true, null);
        var indexes = new List<IndexInfo> { signature };
        checker.AppendComputedIndexes(indexes, [], TypeFlags.ESSymbol, TypeFlags.ESSymbol);
        Assert.Same(signature, Assert.Single(indexes));
    }
}
