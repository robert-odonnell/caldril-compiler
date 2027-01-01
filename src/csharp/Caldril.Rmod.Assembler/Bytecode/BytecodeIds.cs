namespace Caldril.Bytecode;

public readonly record struct Register(uint Value);
public readonly record struct LocalSlot(uint Value);
public readonly record struct FunctionIndex(uint Value);
public readonly record struct ImportIndex(uint Value);
// An entry of a module's ERROR_CODES.
public readonly record struct ErrorCodeIndex(uint Value);
public readonly record struct TemplateIndex(uint Value);
public readonly record struct TypeTemplateIndex(uint Value);
public readonly record struct InstructionOffset(uint Value);

public readonly record struct LabelId(uint Value)
{
    public bool IsValid => Value != 0;
}

public readonly record struct InstructionId(uint Value);
