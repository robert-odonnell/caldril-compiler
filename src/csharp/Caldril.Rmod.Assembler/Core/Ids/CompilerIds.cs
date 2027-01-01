namespace Caldril.Core;

public readonly record struct SourceId(int Value)
{
    public bool IsValid => Value > 0;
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
    public override string ToString() => Value;
}
