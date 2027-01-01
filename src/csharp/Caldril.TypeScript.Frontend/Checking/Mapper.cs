// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/mapper.go: TypeMapper,
// TypeMapperKind, getMappedType, newTypeMapper, combineTypeMappers, mapTypeWithCompositeMapper,
// mergeTypeMappers, prependTypeMapping, appendTypeMapping, SimpleTypeMapper, ArrayTypeMapper,
// ArrayToSingleTypeMapper, DeferredTypeMapper, FunctionTypeMapper, MergedTypeMapper,
// CompositeTypeMapper.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Go's tagged structs become subclasses with virtual Map and
// MapsThisOnly. Deferred: InferenceTypeMapper and newBackreferenceMapper belong with
// inference (inference.go), which wave 2 ports; InferenceMapper here is the seam it fills.

namespace Caldril.TypeScript.Frontend.Checking;

internal enum TypeMapperKind
{
    Unknown,
    Simple,
    Array,
    ArrayToSingle,
    Deferred,
    Function,
    Merged,
    Composite,
    Inference,
}

internal abstract class TypeMapper(TypeMapperKind kind)
{
    public TypeMapperKind Kind { get; } = kind;

    public abstract Type Map(Type t);

    public virtual bool MapsThisOnly() => false;

    // Factory functions

    public static Type GetMappedType(Type t, TypeMapper mapper) => mapper.Map(Checker.GetNonDistributedTypeParameter(t));

    public static TypeMapper NewTypeMapper(IReadOnlyList<Type> sources, IReadOnlyList<Type> targets) =>
        sources.Count == 1 ? new SimpleTypeMapper(sources[0], targets[0]) : new ArrayTypeMapper(sources, targets);

    public static TypeMapper? MergeTypeMappers(TypeMapper? m1, TypeMapper? m2) =>
        m1 is not null ? new MergedTypeMapper(m1, m2!) : m2;

    public static TypeMapper PrependTypeMapping(Type source, Type target, TypeMapper? mapper) =>
        mapper is null
            ? new SimpleTypeMapper(Checker.GetNonDistributedTypeParameter(source), target)
            : new MergedTypeMapper(new SimpleTypeMapper(Checker.GetNonDistributedTypeParameter(source), target), mapper);

    public static TypeMapper AppendTypeMapping(TypeMapper? mapper, Type source, Type target) =>
        mapper is null
            ? new SimpleTypeMapper(Checker.GetNonDistributedTypeParameter(source), target)
            : new MergedTypeMapper(mapper, new SimpleTypeMapper(Checker.GetNonDistributedTypeParameter(source), target));
}

internal sealed class SimpleTypeMapper(Type source, Type target) : TypeMapper(TypeMapperKind.Simple)
{
    public Type Source { get; } = source;

    public Type Target { get; } = target;

    public override Type Map(Type t) => t == Source ? Target : t;

    public override bool MapsThisOnly() => Checker.IsThisTypeParameter(Source);
}

internal sealed class ArrayTypeMapper(IReadOnlyList<Type> sources, IReadOnlyList<Type> targets) : TypeMapper(TypeMapperKind.Array)
{
    public IReadOnlyList<Type> Sources { get; } = sources;

    public IReadOnlyList<Type> Targets { get; } = targets;

    public override Type Map(Type t)
    {
        for (var i = 0; i < Sources.Count; i++)
        {
            if (t == Sources[i])
                return Targets[i];
        }
        return t;
    }

    public override bool MapsThisOnly() => Sources.Count == 1 && Checker.IsThisTypeParameter(Sources[0]);
}

internal sealed class ArrayToSingleTypeMapper(IReadOnlyList<Type> sources, Type target) : TypeMapper(TypeMapperKind.ArrayToSingle)
{
    public IReadOnlyList<Type> Sources { get; } = sources;

    public Type Target { get; } = target;

    public override Type Map(Type t) => Sources.Contains(t) ? Target : t;

    public override bool MapsThisOnly() => Sources.Count == 1 && Checker.IsThisTypeParameter(Sources[0]);
}

internal sealed class DeferredTypeMapper(IReadOnlyList<Type> sources, IReadOnlyList<Func<Type>> targets) : TypeMapper(TypeMapperKind.Deferred)
{
    public IReadOnlyList<Type> Sources { get; } = sources;

    public IReadOnlyList<Func<Type>> Targets { get; } = targets;

    public override Type Map(Type t)
    {
        for (var i = 0; i < Sources.Count; i++)
        {
            if (t == Sources[i])
                return Targets[i]();
        }
        return t;
    }

    public override bool MapsThisOnly() => Sources.Count == 1 && Checker.IsThisTypeParameter(Sources[0]);
}

internal sealed class FunctionTypeMapper(Func<Type, Type> fn) : TypeMapper(TypeMapperKind.Function)
{
    public override Type Map(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return fn(t);
    }
}

internal sealed class MergedTypeMapper(TypeMapper m1, TypeMapper m2) : TypeMapper(TypeMapperKind.Merged)
{
    public TypeMapper M1 { get; } = m1;

    public TypeMapper M2 { get; } = m2;

    public override Type Map(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return M2.Map(M1.Map(t));
    }
}

internal sealed class CompositeTypeMapper(Checker c, TypeMapper m1, TypeMapper m2) : TypeMapper(TypeMapperKind.Composite)
{
    public TypeMapper M1 { get; } = m1;

    public TypeMapper M2 { get; } = m2;

    public override Type Map(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var t1 = M1.Map(t);
        if (t1 != t)
            return c.InstantiateType(t1, M2)!;
        return M2.Map(t);
    }
}

// The inference mapper (inference.go InferenceTypeMapper) maps each type parameter of an
// inference context to its inferred type. Inference is wave 2's; this is the seam: Infer
// returns the inferred type for an inference index, fixing it first when `fixing` is set.
internal sealed class InferenceTypeMapper(IReadOnlyList<Type> typeParameters, Func<int, bool, Type> infer, bool fixing) : TypeMapper(TypeMapperKind.Inference)
{
    public override Type Map(Type t)
    {
        for (var i = 0; i < typeParameters.Count; i++)
        {
            if (t == typeParameters[i])
                return infer(i, fixing);
        }
        return t;
    }
}

internal sealed partial class Checker
{
    public TypeMapper? CombineTypeMappers(TypeMapper? m1, TypeMapper? m2) =>
        m1 is not null ? new CompositeTypeMapper(this, m1, m2!) : m2;

    public Type MapTypeWithCompositeMapper(Type t, TypeMapper? m1, TypeMapper m2)
    {
        if (m1 is null)
            return TypeMapper.GetMappedType(t, m2);
        var t1 = TypeMapper.GetMappedType(t, m1);
        if (t1 != t)
            return InstantiateType(t1, m2)!;
        return TypeMapper.GetMappedType(t, m2);
    }
}
