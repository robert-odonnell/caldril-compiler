using System.Numerics;

namespace Caldril.TypeScript.Frontend.Ast;

// Most nodes have at most one slot. Keep that one directly, and several in an array,
// in the order of their bits. A slot follows as many others as there are bits below its own.
internal partial class Node
{
    private enum Slot
    {
        NameSlot, ExpressionSlot, TypeSlot, ArgumentsList, InitializerSlot, BodySlot,
        PostfixTokenSlot, ColonTokenSlot, EqualsTokenSlot, QuestionTokenSlot, DotDotDotTokenSlot, AsteriskTokenSlot,
        PropertyNameSlot, LeftSlot, RightSlot, OperatorTokenSlot, ConstraintSlot, DefaultTypeSlot,
        ImportClauseSlot, NamedBindingsSlot, ExportClauseSlot, ModuleSpecifierSlot, LabelSlot, StatementSlot,
        ElseStatementSlot, ConditionSlot, IncrementorSlot, CatchClauseSlot, FinallyBlockSlot, VariableDeclarationSlot,
        WhenTrueSlot, WhenFalseSlot, CheckTypeSlot, ExtendsTypeSlot, TrueTypeSlot, FalseTypeSlot,
        TypeParameterSlot, ReadonlyTokenSlot, NameTypeSlot, ObjectAssignmentInitializerSlot, TemplateSlotNode, DeclarationListSlot,
        ModifiersList, ParametersList, TypeParametersList, TypeArgumentsList, TemplatePieces, MembersList,
        StatementsList, ElementsList, PropertiesList, DeclarationsList, HeritageClausesList, TypesList,
        ClausesList, LocalSymbolSlot, LocalsSlot, NextContainer, QuestionDotTokenSlot, BodyExitFlow,
        ReturnFlow, FallthroughFlow, CreationFlow, ModuleAttributesSlot,
    }

    private enum Extra { EntryFlow, SymbolSlot, ProjectionSourceText, Text }

    private ulong maskOrStart;
    private int SlotStart => content is Layout ? PackedStart : 0;
    private byte extra;
    private object? slots;

    private T? Get<T>(Slot slot) where T : class
    {
        var bit = 1UL << (int)slot;
        var mask = Mask;
        if ((mask & bit) == 0) return null;
        return (T?)(slots is object?[] array ? array[SlotStart + BitOperations.PopCount(mask & (bit - 1))] : slots);
    }

    private T? Get<T>(Extra slot) where T : class
    {
        var bit = 1U << (int)slot;
        if ((extra & bit) == 0) return null;
        return (T?)(slots is object?[] array ? array[SlotStart + BitOperations.PopCount(Mask) + BitOperations.PopCount(extra & (bit - 1))] : slots);
    }

    // One thread builds and binds a file, and nobody else has its nodes until it is done.
    private void Set(Slot slot, object? value)
    {
        Unpack();
        var bit = 1UL << (int)slot;
        var present = (maskOrStart & bit) != 0;
        if (!present && value is null) return;
        Put(BitOperations.PopCount(maskOrStart & (bit - 1)), present, value);
        maskOrStart |= bit;
    }

    private void Set(Extra slot, object? value)
    {
        Unpack();
        var bit = (byte)(1 << (int)slot);
        var present = (extra & bit) != 0;
        if (!present && value is null) return;
        Put(BitOperations.PopCount(maskOrStart) + BitOperations.PopCount((uint)(extra & (bit - 1))), present, value);
        extra |= bit;
    }

    private void Put(int at, bool present, object? value)
    {
        if (slots is not object?[] array)
        {
            if (present || (maskOrStart == 0 && extra == 0)) slots = value;
            else slots = at == 0 ? new object?[] { value, slots } : new object?[] { slots, value };
            return;
        }
        if (present)
        {
            array[at] = value;
            return;
        }
        var grown = new object?[array.Length + 1];
        Array.Copy(array, grown, at);
        grown[at] = value;
        Array.Copy(array, at, grown, at + 1, array.Length - at);
        slots = grown;
    }
}
