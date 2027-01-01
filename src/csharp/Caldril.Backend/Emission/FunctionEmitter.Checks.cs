using System.Globalization;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // spec: CMP-HIL-005(5), VM-EXEC-010(2). Remember one successful
    // narrowing within a straight-line run. Never move its first check.
    // Only exact presence conversions that keep the same handle qualify.
    // Keep the store to the Let target. The verifier accepts compatible
    // representations, so check the exact types here.
    private static IrStatement.Assign ReuseNarrowing(IrStatement.Assign assignment,
        ref (IrLocal Source, IrLocal Result)? available)
    {
        var (target, value) = assignment;
        IrLocal? source = value switch
        {
            IrExpression.Narrow(IrExpression.Local local, _) => local.Source,
            IrExpression.Let(var held, IrExpression.Local local, IrExpression.Conditional(
                IrExpression.Unary(IrUnaryOperator.Not, IrExpression.IsNull(IrExpression.Local test)),
                IrExpression.Narrow(IrExpression.Local read, _), IrExpression.Trap))
                when held == test.Source && held == read.Source && held.Type == local.Type => local.Source,
            _ => null
        };
        if (source != null && source.Type.IsNullable && source.Type.NonNull() == target.Type && value.Type == target.Type &&
            target.Type.Kind is IrTypeKind.Class or IrTypeKind.String && target.Index != source.Index)
        {
            if (available is { } prior && prior.Source == source)
            {
                var saved = new IrExpression.Local(prior.Result);
                assignment = assignment with { Value = value is IrExpression.Let let ? let with { Body = saved } : saved };
            }
            available = (source, target);
        }
        else if (available is { } pair && (target.Index == pair.Source.Index || target.Index == pair.Result.Index ||
            value is not (IrExpression.Local or IrExpression.Number or IrExpression.Boolean or IrExpression.String or
                IrExpression.GetField { Target: IrExpression.Local } or IrExpression.Binary { Left: IrExpression.Local or IrExpression.Number,
                    Right: IrExpression.Local or IrExpression.Number })))
            available = null;
        return assignment;
    }

    // spec: RMOD-SECTIONS-012(2). A profile check reports its original
    // obligation, which can be in a different file from the helper.
    private bool TryGuardSite(TrapCode code, string message, IrSpan? failure, out uint index, out bool useFailureSpan)
    {
        useFailureSpan = !TrySite(code, message, out index);
        if (!useFailureSpan) return true;
        if (message.Length == 0 || code is not (TrapCode.InvalidArray or TrapCode.NullDeref or TrapCode.TypeMismatch or TrapCode.FellOffEnd))
            return false;
        var reason = context.Builder.InternString(message);
        var at = failure ?? (openSpans.TryPeek(out var enclosing) ? enclosing : null);
        if (at is { } span && program.CheckPosition != null)
        {
            var (line, column) = program.CheckPosition(span);
            return context.TryCheckSite(new(0, line, column, line, column, (uint)reason.Value - 1, code),
                program.SourceNames[span.Source], out index);
        }
        return context.TryCheckSite(new(0, 0, 0, 0, 0, (uint)reason.Value - 1, code, Unpositioned: true), null, out index);
    }

    private bool TrySite(TrapCode code, string message, out uint index)
    {
        index = 0;
        if (code is not (TrapCode.InvalidArray or TrapCode.NullDeref or TrapCode.TypeMismatch or TrapCode.FellOffEnd))
            return false;
        var split = message.IndexOf(": ", StringComparison.Ordinal);
        if (split <= 0 || split + 2 >= message.Length)
            return false;
        var prefix = message.AsSpan(0, split);
        var columnAt = prefix.LastIndexOf(':');
        if (columnAt <= 0 || !Coordinate(prefix[(columnAt + 1)..], out var column))
            return false;
        var lineAt = prefix[..columnAt].LastIndexOf(':');
        if (lineAt <= 0 || !Coordinate(prefix[(lineAt + 1)..columnAt], out var line))
            return false;

        var builder = context.Builder;
        var file = message[..lineAt];
        builder.InternString(file); // Preserve the existing order of CODE operands.
        var reason = builder.InternString(message[(split + 2)..]);
        return context.TryCheckSite(new(0, line, column, line, column, (uint)reason.Value - 1, code), file, out index);

        static bool Coordinate(ReadOnlySpan<char> part, out uint value) =>
            uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value != 0 && part[0] != '0';
    }

    // spec: OPCODE-010(2), CMP-IR-014(2). Either arm can be the hard
    // trap. Keep the condition's own evaluation and the failing arm's span.
    private Register? GuardedValue(IrExpression.Conditional conditional)
    {
        var (test, yes, no) = conditional;
        if (yes is IrExpression.Trap)
            (test, yes, no) = (IrCode.Not(test), no, yes);
        if (no is not IrExpression.Trap trap || !TryGuardSite(trap.Code, trap.Message, trap.Span, out var site, out var useFailureSpan))
            return null;
        var condition = Value(test);
        // Existing direct guards inherit the conditional's span. For a
        // former branch to EmitTrap, keep the trap's more specific span.
        var direct = test is IrExpression.GetField or IrExpression.Local or IrExpression.HasType;
        using (EnterSpan(direct && !useFailureSpan ? null : trap.Span))
            code.EmitGuard(condition, site);
        Release(condition);

        // spec: CMP-HIL-005(5). The guard just checked this very local.
        // Keep any witness cast the narrower representation requires.
        if (test is IrExpression.Unary(IrUnaryOperator.Not, IrExpression.IsNull(IrExpression.Local local)) &&
            yes is IrExpression.Narrow(IrExpression.Local read, var target) narrow &&
            read.Source == local.Source && local.Type.IsNullable && target == local.Type.NonNull() && !target.IsShape)
        {
            using var span = EnterSpan(narrow.Span);
            return EmitNarrow(narrow, knownPresent: true);
        }
        return Value(yes);
    }

    // spec: OPCODE-010(2)
    private bool EmitGuard(IrStatement.If statement)
    {
        if (statement is not { Then: [IrStatement.Trap trap], Else.IsEmpty: true } ||
            !TryGuardSite(trap.Code, trap.Message, trap.Span, out var site, out var useFailureSpan))
            return false;
        var mustHold = statement.Condition is IrExpression.Unary(IrUnaryOperator.Not, var good)
            ? good : IrCode.Not(statement.Condition);
        var condition = Value(mustHold);
        using (EnterSpan(useFailureSpan ? trap.Span : null))
            code.EmitGuard(condition, site);
        Release(condition);
        return true;
    }

    // spec: OPCODE-010(2). An emitted narrowing or foreign presence
    // check already has its operand. Keep the original span on GUARD.
    private void GuardPresent(Register value, TrapCode failure, string message)
    {
        var absent = TestNull(value);
        if (TryGuardSite(failure, message, null, out var site, out _))
        {
            code.EmitUnary(OpCode.BoolNot, absent, absent);
            code.EmitGuard(absent, site);
            Release(absent);
            return;
        }
        var present = code.CreateLabel();
        code.EmitBranchFalse(absent, present);
        Release(absent);
        EmitTrap(failure, message);
        code.MarkLabel(present);
    }

    // Compare only locals and literals. Re-evaluating a property or a call
    // could change either the array or the key.
    private static bool Bounds(IrExpression test, IrExpression array, IrExpression key, bool append) =>
        array is IrExpression.Local && array.Type.IsArray && !array.Type.IsNullable && !array.Type.IsByteArray &&
        // Erased arrays may have a narrower backing store. Their reads
        // still need the dynamic boxing path.
        !array.Type.ElementType().IsTypeParameter && array.Type.ElementType().Kind != IrTypeKind.Object &&
        key is IrExpression.Local or IrExpression.Number && key.Type == IrType.Number &&
        test is IrExpression.Logical(IrLogicalOperator.And,
            IrExpression.Logical(IrLogicalOperator.And,
                IrExpression.Binary(IrBinaryOperator.GreaterOrEqual, var left, IrExpression.Number(0), _),
                IrExpression.Binary(IrBinaryOperator.Equal, IrExpression.Intrinsic(IntrinsicId.F64Trunc, [var whole], _), var right, _)),
            IrExpression.Binary(var comparison, var index, IrExpression.ArrayLength(var source), _)) &&
        comparison == (append ? IrBinaryOperator.LessOrEqual : IrBinaryOperator.Less) &&
        left == key && right == key && whole == key && index == key && source == array;

    // spec: OPCODE-010(3), OPCODE-010(5)
    private bool EmitCheckedPair(IrStatement first, IrStatement next)
    {
        if (first is not IrStatement.If(IrExpression.Unary(IrUnaryOperator.Not, var test),
            [IrStatement.Trap(TrapCode.InvalidArray, var message)], []))
            return false;
        if (next is IrStatement.Assign(var target, IrExpression.ArrayGet(var array, var key) get) &&
            Bounds(test, array, key, false) && TrySite(TrapCode.InvalidArray, message, out var read))
        {
            using var span = EnterSpan(first.Span);
            var result = EmitArray(get, read);
            code.EmitStoreLocal(Slot(target), result);
            Release(result);
            return true;
        }
        if (next is not IrStatement.If(IrExpression.Binary(IrBinaryOperator.Equal, var at, IrExpression.ArrayLength(var list), _),
                [IrStatement.Evaluate(IrExpression.ArrayAppend(var receiver, IrExpression.ArrayLiteral(_, [var item])))],
                [IrStatement.ArraySet(var to, var where, var value) set]) ||
            !Bounds(test, to, where, true) || to != list || to != receiver || where != at || item != value ||
            value is not (IrExpression.Local or IrExpression.Number or IrExpression.Boolean or IrExpression.String or IrExpression.Null) ||
            !TrySite(TrapCode.InvalidArray, message, out var write))
            return false;
        using (EnterSpan(first.Span))
            EmitArraySet(set, write);
        return true;
    }
}

internal sealed partial class ModuleEmitterContext
{
    // spec: RMOD-SECTIONS-012(1). Share identical sites and fall back to
    // the original trap sequence once the section is full.
    private readonly OrderedDictionary<(CheckSite Site, string? File), uint> checkSites = [];

    internal bool TryCheckSite(CheckSite site, string? file, out uint index)
    {
        if (checkSites.TryGetValue((site, file), out index))
            return true;
        if (checkSites.Count == 65_536)
            return false;
        index = (uint)checkSites.Count;
        checkSites.Add((site, file), index);
        return true;
    }

    // spec: RMOD-SECTIONS-012(1). Intern new file names only after CODE is complete.
    internal void AddCheckSites()
    {
        foreach (var (site, file) in checkSites.Keys)
            Builder.AddSite(file == null ? site : site with { File = (uint)Builder.InternString(file).Value - 1 });
    }
}
