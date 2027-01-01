using Caldril.TypeScript.Frontend.Checking;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// The checker can construct and reduce types without source files or a compiler run.
[Trait("Area", "FrontendRecipes")]
public sealed class TypeConstructionRecipeTests
{
    private readonly Checker checker = new([], new CompilerOptions { Strict = true });

    [Fact]
    public void TypeQueriesKeepTheirKindsAndKeyFormsSeparate()
    {
        var cache = new TypeCache();
        var read = (CachedTypeKind.IndexedAccessForReading, 13);
        var write = (CachedTypeKind.IndexedAccessForWriting, 13);
        cache[read] = checker.NumberType;
        cache[write] = checker.BooleanType;
        cache[(CachedTypeKind.IndexedAccessForReading, 12)] = checker.AnyType;
        cache[read] = checker.StringType;
        Assert.Same(checker.StringType, cache.GetValueOrDefault(read));
        Assert.Same(checker.BooleanType, cache.GetValueOrDefault(write));

        var table = new TypeKeyTable<int>();
        table[new TypeKey(1, 2)] = 1;
        table[new TypeKey(2, 1)] = 2;
        table[new TypeKey("1,2@3")] = 3;
        table[new TypeKey(1, 2)] = 4;
        Assert.Equal(3, table.Count);
        Assert.True(table.TryGetValue(new TypeKey(1, 2), out var result));
        Assert.Equal(4, result);
    }

    [Fact]
    public void TypeListKeysDistinguishRunsAndTheirEnds()
    {
        static string Key(params int[] ids) => Checker.GetTypeListKey([.. ids.Select(id => new CheckerType { Id = id })]);

        string[] keys =
        [
            Key(1, 1, 1, 2, 3, 4), Key(1, 1, 1, 1, 2, 3, 4), Key(1, 2, 3, 2, 3, 4),
            Key(1, 1, 1, 2, 3), Key(1, 3, 2, 3), Key(1, 1, 1, 2, 2, 2), Key(1, 3, 2, 4),
        ];
        Assert.Distinct(keys);
    }

    [Fact]
    public void WideningRequiresFreshnessWhereBaseTypesDoNot()
    {
        (CheckerType Literal, CheckerType Primitive)[] cases =
        [
            (checker.GetStringLiteralType("a"), checker.StringType),
            (checker.GetNumberLiteralType(3), checker.NumberType),
            (checker.GetBigIntLiteralType(new PseudoBigInt(false, "7")), checker.BigintType),
            (checker.BooleanType.Types()[0], checker.BooleanType),
        ];
        foreach (var (literal, primitive) in cases)
        {
            Assert.Same(literal, checker.GetWidenedLiteralType(literal));
            Assert.Same(primitive, checker.GetWidenedLiteralType(checker.GetFreshTypeOfLiteralType(literal)));
            Assert.Same(primitive, checker.GetBaseTypeOfLiteralType(literal));
            Assert.Same(primitive, checker.GetBaseTypeOfLiteralTypeForComparison(literal));
        }
    }

    [Fact]
    public void ComparisonUsesThePrimitiveEvenForEnumLiterals()
    {
        // A member without a declaring symbol retains its own enum identity.
        var text = new LiteralType { Flags = TypeFlags.EnumLiteral | TypeFlags.StringLiteral };
        var number = new LiteralType { Flags = TypeFlags.EnumLiteral | TypeFlags.NumberLiteral };
        var computed = new LiteralType { Flags = TypeFlags.Enum };
        foreach (var member in new[] { text, number, computed })
        {
            Assert.Same(member, checker.GetBaseTypeOfLiteralType(member));
            Assert.Same(member == text ? checker.StringType : checker.NumberType, checker.GetBaseTypeOfLiteralTypeForComparison(member));
        }
    }

    [Fact]
    public void UnionAndIntersectionKeepOppositeSidesOfTheSamePair()
    {
        var literal = checker.GetStringLiteralType("x");
        var fresh = checker.GetFreshTypeOfLiteralType(literal);
        Assert.Same(literal, checker.GetUnionType([fresh, literal]));
        Assert.Same(checker.StringType, checker.GetUnionType([literal, fresh, checker.StringType]));
        Assert.Same(literal, checker.GetIntersectionType([checker.StringType, fresh]));
        Assert.Same(literal, checker.GetIntersectionType([literal, checker.StringType]));
    }

    [Fact]
    public void VoidCoversUndefinedOnlyForSubtypeReductionOfAUnion()
    {
        CheckerType[] types = [checker.UndefinedType, checker.VoidType];
        Assert.True(checker.GetUnionType(types).IsUnion());
        Assert.Same(checker.VoidType, checker.GetUnionTypeEx(types, UnionReduction.Subtype, null, null));
        Assert.Same(checker.UndefinedType, checker.GetIntersectionType(types));
    }

    [Fact]
    public void ATemplateCoversOnlyMatchingStrings()
    {
        var template = checker.GetTemplateLiteralType(["get", ""], [checker.StringType]);
        var unmatched = checker.GetStringLiteralType("setX");
        Assert.Same(checker.StringType, checker.GetBaseTypeOfLiteralType(template));
        Assert.Same(template, checker.GetWidenedLiteralType(template));
        var union = checker.GetUnionType([checker.GetStringLiteralType("getX"), template, unmatched, checker.GetStringLiteralType("getY")]);
        Assert.Equal(2, union.Types().Count);
        Assert.Contains(template, union.Types());
        Assert.Contains(unmatched, union.Types());
    }

    [Fact]
    public void AVariableOnEitherSideReplacesOnlyItsOwnFullyCoveredConstraint()
    {
        var variable = checker.NewTypeParameter(null).AsTypeParameter();
        var other = checker.NewTypeParameter(null).AsTypeParameter();
        variable.Constraint = other.Constraint = checker.GetUnionType([checker.StringType, checker.NumberType]);
        var text = checker.GetIntersectionType([variable, checker.StringType]);
        var number = checker.GetIntersectionType([checker.NumberType, variable]);
        var unrelated = checker.GetIntersectionType([other, checker.NumberType]);
        Assert.Same(variable, checker.GetUnionType([text, number]));
        var partial = checker.GetUnionType([text, unrelated]);
        Assert.Contains(text, partial.Types());
        Assert.Contains(unrelated, partial.Types());
        var unreduced = checker.GetIntersectionTypeEx([checker.NumberType, variable], IntersectionFlags.NoConstraintReduction, null);
        Assert.Contains(unreduced, checker.GetUnionType([text, unreduced]).Types());
    }

    [Fact]
    public void ErrorDominatesAnyInBothConstructions()
    {
        Assert.Same(checker.ErrorType, checker.GetUnionType([checker.AnyType, checker.ErrorType]));
        Assert.Same(checker.ErrorType, checker.GetIntersectionType([checker.AnyType, checker.ErrorType]));
    }
}
