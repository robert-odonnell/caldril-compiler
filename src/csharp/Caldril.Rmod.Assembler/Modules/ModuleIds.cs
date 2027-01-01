namespace Caldril.Modules;

public interface IModuleArenaId<TSelf>
    where TSelf : struct, IModuleArenaId<TSelf>
{
    int Value { get; }

    static abstract TSelf FromValue(int value);
}

public readonly record struct ModuleStringId(int Value) : IModuleArenaId<ModuleStringId>
{
    public bool IsValid => Value > 0;

    public static ModuleStringId FromValue(int value) => new(value);
}

public readonly record struct ModuleTypeId(int Value) : IModuleArenaId<ModuleTypeId>
{
    public bool IsValid => Value > 0;

    public static ModuleTypeId FromValue(int value) => new(value);
}

public readonly record struct ModuleTokenId(int Value) : IModuleArenaId<ModuleTokenId>
{
    public bool IsValid => Value > 0;

    public static ModuleTokenId FromValue(int value) => new(value);
}

public readonly record struct InstantiationRequestId(int Value) : IModuleArenaId<InstantiationRequestId>
{
    public bool IsValid => Value > 0;

    public static InstantiationRequestId FromValue(int value) => new(value);
}

public readonly record struct ModuleOrdinal
{
    public ModuleOrdinal(uint value) => Value = value;
    public uint Value { get; }
}

public readonly record struct ModuleIdentity
{
    private readonly string? value;

    public ModuleIdentity(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        this.value = value;
    }

    public string Value => value ?? string.Empty;
    public bool IsValid => value is not null;
    public override string ToString() => Value;
}
