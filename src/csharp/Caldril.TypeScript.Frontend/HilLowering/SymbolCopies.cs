using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-TOKEN-006(11), TS-PATTERN-004(4). Rest and spread
    // copy symbol properties too. Keep their actual keys off the
    // string dictionary used for enumeration and JSON.
    private int? copiedSymbols;
    private bool? copiesSymbols;
    private bool CopiesSymbols => copiesSymbols ??= HasCopies && AllOps.Any(pair =>
        pair.Op.Class?.Fields.Any(member => member.IsStatic && member.Name.StartsWith("[Symbol.", StringComparison.Ordinal)) == true ||
        pair.Op.Kind == OpKind.Key || pair.Op.Result?.Type.Kinds.HasFlag(Kinds.Symbol) == true ||
        pair.Op.Parts.Any(part => part.Key != null || part.Name?.StartsWith("[Symbol.", StringComparison.Ordinal) == true));

    private IrExpression.GetField SymbolCopies() => WeakTable(ref copiedSymbols, "<>copiedSymbols");

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-015(5)
        internal IrFunction SymbolList(int id, IrShape view)
        {
            var target = Get(Local("this", IrType.Of(id)));
            var keys = Local("keys", IrType.ArrayOf(owner.SymbolType()));
            body.Add(Set(keys, ArrayOf(owner.SymbolType())));
            var fields = owner.classes[id].Fields;
            for (var i = 0; i < fields.Length; ++i)
            {
                var field = fields[i];
                if (FieldKey(target, i, field) is { } key && key.Type != IrType.String &&
                    !owner.autoFields.Contains((id, i)))
                {
                    var append = Do(new IrExpression.ArrayAppend(Get(keys), ArrayOf(owner.SymbolType(), Fit(key, owner.SymbolType()))));
                    body.Add(IrCode.If(And(Defined(target, field), IsSymbol(key)), append));
                }
                if (field.AssignedFlag != null) ++i;
            }
            body.Add(Return(Fit(Get(keys), Any)));
            return new(view.DebugName, IrFunctionKind.Method, id, 0, [.. locals], Any, [.. body]);
        }

        private IrExpression.Let SymbolKeys(IrExpression source)
        {
            var slot = owner.KeySlot(KeyAction.Symbols, here, out var shape).Slots[0];
            var obj = Fit(source, Any);
            var direct = new IrExpression.ShapeCall(new IrExpression.Narrow(obj, shape), slot.Member, [], Any);
            var keys = Cond(new IrExpression.HasType(obj, shape),
                Fit(direct, IrType.ArrayOf(owner.SymbolType())), ArrayOf(owner.SymbolType()));
            return WithCopiedSymbols(source, keys, map =>
                owner.library.CollectionKeys(owner.library.MapOf(owner.SymbolType(), Any), map));
        }

        private IrExpression.Let WithCopiedSymbols(IrExpression source, IrExpression fallback, Func<IrExpression, IrExpression> found)
        {
            var saved = Local("symbols", Any);
            var lookup = RuntimeLibrary.WeakEntry(owner.SymbolCopies(), Fit(source, IrType.Object));
            var map = new IrExpression.Narrow(Get(saved), owner.library.MapOf(owner.SymbolType(), Any).Type);
            var maybe = Cond(Is(Fit(source, Any), IrTypeOfKind.Object), lookup, new IrExpression.Null(Any));
            return new IrExpression.Let(saved, maybe, Cond(new IrExpression.IsNull(Get(saved)), fallback, found(map)));
        }

        private IrExpression CopiedSymbol(KeyAction action, IrExpression obj, IrExpression key,
            IrExpression? value, IrExpression fallback)
        {
            if (!owner.CopiesSymbols || key.Type == IrType.String) return fallback;
            var symbol = owner.SymbolType();
            var table = owner.library.MapOf(symbol, Any);
            var name = Fit(key, symbol);
            var read = WithCopiedSymbols(obj, fallback, map => action switch
            {
                KeyAction.Read => owner.library.MapGet(table, map, name, Presence.OrAbsent),
                KeyAction.Write => new IrExpression.Sequence([Do(owner.library.MapSet(table, map, name, Fit(value!, Any)))], True),
                KeyAction.Bind or KeyAction.Send => BindCopied(obj,
                    owner.library.MapGet(table, map, name, Presence.OrAbsent), action == KeyAction.Send),
                _ => owner.library.CollectionHas(table, map, name),
            });
            return key.Type == symbol ? read : Cond(IsSymbol(key), read, fallback);
        }
    }
}
