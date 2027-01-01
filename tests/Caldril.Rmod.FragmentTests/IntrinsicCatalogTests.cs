namespace Caldril.Rmod.FragmentTests;

public sealed class IntrinsicCatalogTests
{
    // spec: INTRINSIC-001(1)
    [Fact]
    public void StdIntrinsicsV0RuleEveryDeclaredIdHasAnArityEntry()
    {
        var ids = Enum.GetValues<IntrinsicId>();

        // Every identity up to the last, but those reserved for another stream and not yet
        // assigned in this build.
        Assert.Equal(
            Enumerable.Range(1, (int)IntrinsicId.LayoutWrite).Where(static id => !IntrinsicCatalog.IsUnassigned(id)),
            ids.Select(static id => (int)id));
        foreach (var id in ids)
        {
            Assert.True(IntrinsicCatalog.TryGet(id, out var entry));
            Assert.Equal(id, entry.Id);
        }
    }

    // spec: INTRINSIC-003(2)
    [Theory]
    [InlineData(IntrinsicId.StringByteLength, 1)]
    [InlineData(IntrinsicId.FiberSpawn, 1)]
    [InlineData(IntrinsicId.ArrayNew, 3)]
    [InlineData(IntrinsicId.FileWrite, 4)]
    [InlineData(IntrinsicId.Cast, 2)]
    [InlineData(IntrinsicId.TypeTest, 2)]
    [InlineData(IntrinsicId.InstanceTypeIdentity, 1)]
    [InlineData(IntrinsicId.TrapRaise, 1)]
    [InlineData(IntrinsicId.StringCodePoints, 3)]
    [InlineData(IntrinsicId.StringAdvance, 3)]
    [InlineData(IntrinsicId.StringIndexOf, 3)]
    [InlineData(IntrinsicId.TrapSetPayload, 1)]
    [InlineData(IntrinsicId.TrapPayload, 0)]
    [InlineData(IntrinsicId.IsClosure, 1)]
    [InlineData(IntrinsicId.ModuleState, 0)]
    [InlineData(IntrinsicId.ModuleStatePublish, 1)]
    [InlineData(IntrinsicId.IsolateSpawnClosure, 2)]
    [InlineData(IntrinsicId.F64Remainder, 2)]
    [InlineData(IntrinsicId.ArrayAppend, 2)]
    [InlineData(IntrinsicId.SourceNumberToString, 1)]
    [InlineData(IntrinsicId.F64Tan, 1)]
    [InlineData(IntrinsicId.F64Asin, 1)]
    [InlineData(IntrinsicId.ArrayTruncate, 2)]
    [InlineData(IntrinsicId.F64Acos, 1)]
    [InlineData(IntrinsicId.F64Atan, 1)]
    [InlineData(IntrinsicId.F64Sinh, 1)]
    [InlineData(IntrinsicId.F64Cosh, 1)]
    [InlineData(IntrinsicId.F64Tanh, 1)]
    [InlineData(IntrinsicId.F64Asinh, 1)]
    [InlineData(IntrinsicId.F64Acosh, 1)]
    [InlineData(IntrinsicId.F64Atanh, 1)]
    [InlineData(IntrinsicId.F64Log2, 1)]
    [InlineData(IntrinsicId.F64Log10, 1)]
    [InlineData(IntrinsicId.F64Log1p, 1)]
    [InlineData(IntrinsicId.F64Expm1, 1)]
    [InlineData(IntrinsicId.F64Cbrt, 1)]
    [InlineData(IntrinsicId.FiberCurrentId, 0)]
    [InlineData(IntrinsicId.StringCut, 3)]
    [InlineData(IntrinsicId.FiberAwait, 1)]
    [InlineData(IntrinsicId.StringParseF64OrNan, 1)]
    [InlineData(IntrinsicId.ProviderCreate, 2)]
    [InlineData(IntrinsicId.ProviderNotFound, 4)]
    [InlineData(IntrinsicId.IsolateOutcome, 3)]
    [InlineData(IntrinsicId.ReadJson, 3)]
    [InlineData(IntrinsicId.RenderValue, 5)]
    [InlineData(IntrinsicId.LayoutSupports, 2)]
    [InlineData(IntrinsicId.LayoutRead, 2)]
    [InlineData(IntrinsicId.LayoutHas, 3)]
    [InlineData(IntrinsicId.LayoutWrite, 3)]
    [InlineData(IntrinsicId.WeakTableNew, 0)]
    [InlineData(IntrinsicId.WeakRefNew, 1)]
    [InlineData(IntrinsicId.WeakRefDeref, 1)]
    [InlineData(IntrinsicId.WeakTableGet, 2)]
    [InlineData(IntrinsicId.WeakTableSet, 3)]
    [InlineData(IntrinsicId.WeakTableHas, 2)]
    [InlineData(IntrinsicId.WeakTableDelete, 2)]
    [InlineData(IntrinsicId.BigIntFromI64, 1)]
    [InlineData(IntrinsicId.BigIntFromU64, 1)]
    [InlineData(IntrinsicId.BigIntFromF64, 1)]
    [InlineData(IntrinsicId.BigIntToI64, 1)]
    [InlineData(IntrinsicId.BigIntToU64, 1)]
    [InlineData(IntrinsicId.BigIntToF64, 1)]
    [InlineData(IntrinsicId.BigIntParse, 2)]
    [InlineData(IntrinsicId.BigIntFormat, 2)]
    [InlineData(IntrinsicId.BigIntUnary, 2)]
    [InlineData(IntrinsicId.BigIntBinary, 3)]
    [InlineData(IntrinsicId.BigIntCompare, 2)]
    [InlineData(IntrinsicId.BigIntCompareNumber, 2)]
    [InlineData(IntrinsicId.BigIntNarrow, 3)]
    [InlineData(IntrinsicId.RegexCheck, 2)]
    [InlineData(IntrinsicId.RegexMatch, 5)]
    [InlineData(IntrinsicId.ByteStorageNew, 2)]
    [InlineData(IntrinsicId.ByteStorageView, 5)]
    [InlineData(IntrinsicId.ByteStorageMetadata, 2)]
    [InlineData(IntrinsicId.ByteStorageBuffer, 1)]
    [InlineData(IntrinsicId.ByteStorageReadNumber, 4)]
    [InlineData(IntrinsicId.ByteStorageWriteNumber, 5)]
    [InlineData(IntrinsicId.ByteStorageReadBigInt, 4)]
    [InlineData(IntrinsicId.ByteStorageWriteBigInt, 5)]
    [InlineData(IntrinsicId.ByteStorageRange, 4)]
    [InlineData(IntrinsicId.ByteStorageSet, 3)]
    [InlineData(IntrinsicId.ByteStorageFillNumber, 4)]
    [InlineData(IntrinsicId.ByteStorageFillBigInt, 4)]
    [InlineData(IntrinsicId.ByteStorageCopyWithin, 4)]
    [InlineData(IntrinsicId.ByteStorageFromBytes, 1)]
    [InlineData(IntrinsicId.ByteStorageToBytes, 1)]
    [InlineData(IntrinsicId.ByteStorageReverse, 1)]
    [InlineData(IntrinsicId.StringToUpperCase, 1)]
    [InlineData(IntrinsicId.StringToLowerCase, 1)]
    [InlineData(IntrinsicId.FiberStart, 1)]
    [InlineData(IntrinsicId.FiberAwaitTurn, 1)]
    [InlineData(IntrinsicId.FiberTurn, 0)]
    [InlineData(IntrinsicId.TimerWait, 1)]
    [InlineData(IntrinsicId.IsArray, 1)]
    [InlineData(IntrinsicId.ArrayGetObject, 2)]
    [InlineData(IntrinsicId.RandomNext, 0)]
    [InlineData(IntrinsicId.StringUnitLength, 1)]
    [InlineData(IntrinsicId.StringUnitAt, 2)]
    [InlineData(IntrinsicId.StringUnitSlice, 3)]
    [InlineData(IntrinsicId.StringUnitIndexOf, 3)]
    [InlineData(IntrinsicId.StringUnitLastIndexOf, 3)]
    [InlineData(IntrinsicId.StringUnitCompare, 2)]
    [InlineData(IntrinsicId.StringFromUnit, 1)]
    [InlineData(IntrinsicId.StringWellFormed, 1)]
    [InlineData(IntrinsicId.RegexUnitCheck, 2)]
    [InlineData(IntrinsicId.RegexUnitMatch, 5)]
    // spec: INTRINSIC-014(1), INTRINSIC-STRING-021(1)
    // spec: INTRINSIC-012(1)
    // spec: INTRINSIC-013(1)
    public void StdIntrinsicsV0RuleRuntimeAritiesArePinned(IntrinsicId id, byte arity)
    {
        Assert.True(IntrinsicCatalog.TryGet(id, out var entry));
        Assert.Equal(arity, entry.RuntimeArity);
    }

    // spec: INTRINSIC-001(1)
    [Fact]
    public void StdIntrinsicsV0RuleUnknownIdsAreRejected()
    {
        Assert.False(IntrinsicCatalog.TryGet((IntrinsicId)0, out _));
        Assert.False(IntrinsicCatalog.TryGet((IntrinsicId)((int)IntrinsicId.LayoutWrite + 1), out _));
        foreach (var id in Enumerable.Range(1, (int)IntrinsicId.LayoutWrite).Where(id => !Enum.IsDefined((IntrinsicId)id)))
        {
            Assert.True(IntrinsicCatalog.IsUnassigned(id));
            Assert.False(IntrinsicCatalog.TryGet((IntrinsicId)id, out _));
        }
    }
}
