using System.Collections.Immutable;

namespace Caldril.Modules;

internal sealed class ModuleTypeIdentityComparer : IEqualityComparer<ModuleTypeIdentity>
{
    public static ModuleTypeIdentityComparer Instance { get; } = new();

    private ModuleTypeIdentityComparer()
    {
    }

    public bool Equals(ModuleTypeIdentity? x, ModuleTypeIdentity? y)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (ReferenceEquals(x, y))
            return true;
        if (x is null || y is null || x.GetType() != y.GetType())
            return false;

        return (x, y) switch
        {
            (ModuleTypeIdentity.BuiltIn left, ModuleTypeIdentity.BuiltIn right) =>
                left.Kind == right.Kind,
            (ModuleTypeIdentity.Nominal left, ModuleTypeIdentity.Nominal right) =>
                left.Module == right.Module &&
                left.Namespace == right.Namespace &&
                string.Equals(left.Name, right.Name, StringComparison.Ordinal) &&
                left.GenericArity == right.GenericArity,
            (ModuleTypeIdentity.Constructed left, ModuleTypeIdentity.Constructed right) =>
                Equals(left.Definition, right.Definition) &&
                ClosedUsesEqual(left.Arguments, right.Arguments),
            (ModuleTypeIdentity.Array left, ModuleTypeIdentity.Array right) =>
                ClosedUsesEqual(left.Element, right.Element),
            (ModuleTypeIdentity.Function left, ModuleTypeIdentity.Function right) =>
                ClosedUsesEqual(left.ReturnType, right.ReturnType) &&
                ParametersEqual(left.Parameters, right.Parameters),
            (ModuleTypeIdentity.Union left, ModuleTypeIdentity.Union right) =>
                ClosedUsesEqual(left.Members, right.Members),
            (ModuleTypeIdentity.Tuple left, ModuleTypeIdentity.Tuple right) =>
                ClosedUsesEqual(left.Elements, right.Elements),
            (ModuleTypeIdentity.StringChoice left, ModuleTypeIdentity.StringChoice right) =>
                !left.Values.IsDefault && !right.Values.IsDefault &&
                left.Values.SequenceEqual(right.Values, StringComparer.Ordinal),
            (ModuleTypeIdentity.Shape left, ModuleTypeIdentity.Shape right) =>
                ShapeMembersEqual(left.Members, right.Members),
            (ModuleTypeIdentity.ShapeRecursion left, ModuleTypeIdentity.ShapeRecursion right) => left.Depth == right.Depth,
            _ => false
        };
    }

    private bool ShapeMembersEqual(ImmutableArray<ShapeMember> left, ImmutableArray<ShapeMember> right)
    {
        if (left.IsDefault || right.IsDefault)
            return left.IsDefault && right.IsDefault;
        if (left.Length != right.Length)
            return false;
        for (var index = 0; index < left.Length; index++)
        {
            var a = left[index];
            var b = right[index];
            if (a is null || b is null)
            {
                if (a is not null || b is not null)
                    return false;
                continue;
            }
            if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal) || a.KeyKind != b.KeyKind || a.Kind != b.Kind || a.Flags != b.Flags ||
                !ClosedUsesEqual(a.Type, b.Type) || !ClosedUsesEqual(a.Parameters, b.Parameters))
                return false;
        }
        return true;
    }

    private sealed record CachedHash(int Value);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModuleTypeIdentity, CachedHash> hashes = new();

    public int GetHashCode(ModuleTypeIdentity obj) => 
        (hashes.TryGetValue(obj, out var known) ? known : hashes.GetValue(obj, key => new CachedHash(ComputeHashCode(key)))).Value;

    private int ComputeHashCode(ModuleTypeIdentity obj)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        ArgumentNullException.ThrowIfNull(obj);
        var hash = new HashCode();
        switch (obj)
        {
            case ModuleTypeIdentity.BuiltIn builtIn:
                hash.Add(0);
                hash.Add(builtIn.Kind);
                break;
            case ModuleTypeIdentity.Nominal nominal:
                hash.Add(1);
                hash.Add(nominal.Module);
                hash.Add(nominal.Namespace);
                hash.Add(nominal.Name, StringComparer.Ordinal);
                hash.Add(nominal.GenericArity);
                break;
            case ModuleTypeIdentity.Constructed constructed:
                hash.Add(2);
                hash.Add(GetHashCode(constructed.Definition));
                AddClosedUses(ref hash, constructed.Arguments);
                break;
            case ModuleTypeIdentity.Array array:
                hash.Add(3);
                AddClosedUse(ref hash, array.Element);
                break;
            case ModuleTypeIdentity.Function function:
                hash.Add(4);
                AddClosedUse(ref hash, function.ReturnType);
                hash.Add(function.Parameters.IsDefault);
                if (!function.Parameters.IsDefault)
                {
                    foreach (var parameter in function.Parameters)
                    {
                        AddClosedUse(ref hash, parameter.Type);
                        hash.Add(parameter.Passing);
                        hash.Add(parameter.Mutability);
                    }
                }
                break;
            case ModuleTypeIdentity.Union union:
                hash.Add(5);
                AddClosedUses(ref hash, union.Members);
                break;
            case ModuleTypeIdentity.Tuple tuple:
                hash.Add(7);
                AddClosedUses(ref hash, tuple.Elements);
                break;
            case ModuleTypeIdentity.ShapeRecursion recursion:
                hash.Add(9);
                hash.Add(recursion.Depth);
                break;
            case ModuleTypeIdentity.Shape shape:
                hash.Add(8);
                hash.Add(shape.Members.IsDefault);
                if (!shape.Members.IsDefault)
                {
                    foreach (var member in shape.Members)
                    {
                        if (member is null)
                            continue;
                        hash.Add(member.Name, StringComparer.Ordinal);
                        hash.Add(member.Kind);
                        hash.Add(member.KeyKind);
                        hash.Add(member.Flags);
                        AddClosedUse(ref hash, member.Type);
                        AddClosedUses(ref hash, member.Parameters);
                    }
                }
                break;
            case ModuleTypeIdentity.StringChoice choice:
                hash.Add(6);
                hash.Add(choice.Values.IsDefault);
                if (!choice.Values.IsDefault)
                {
                    foreach (var text in choice.Values)
                        hash.Add(text, StringComparer.Ordinal);
                }
                break;
        }

        return hash.ToHashCode();
    }

    private bool ClosedUsesEqual(
        ImmutableArray<ClosedModuleTypeUse> left,
        ImmutableArray<ClosedModuleTypeUse> right)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (left.IsDefault || right.IsDefault)
            return left.IsDefault && right.IsDefault;
        if (left.Length != right.Length)
            return false;
        for (var index = 0; index < left.Length; index++)
        {
            if (!ClosedUsesEqual(left[index], right[index]))
                return false;
        }
        return true;
    }

    private bool ParametersEqual(
        ImmutableArray<ClosedModuleParameterType> left,
        ImmutableArray<ClosedModuleParameterType> right)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (left.IsDefault || right.IsDefault)
            return left.IsDefault && right.IsDefault;
        if (left.Length != right.Length)
            return false;
        for (var index = 0; index < left.Length; index++)
        {
            var leftParameter = left[index];
            var rightParameter = right[index];
            if (!ClosedUsesEqual(leftParameter.Type, rightParameter.Type) ||
                leftParameter.Passing != rightParameter.Passing ||
                leftParameter.Mutability != rightParameter.Mutability)
            {
                return false;
            }
        }
        return true;
    }

    private bool ClosedUsesEqual(ClosedModuleTypeUse left, ClosedModuleTypeUse right) {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return left.Nullability == right.Nullability && Equals(left.Identity, right.Identity);
    }

    private void AddClosedUses(ref HashCode hash, ImmutableArray<ClosedModuleTypeUse> values)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        hash.Add(values.IsDefault);
        if (values.IsDefault)
            return;
        foreach (var value in values)
            AddClosedUse(ref hash, value);
    }

    private void AddClosedUse(ref HashCode hash, ClosedModuleTypeUse value)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        hash.Add(value.Nullability);
        hash.Add(GetHashCode(value.Identity));
    }
}
