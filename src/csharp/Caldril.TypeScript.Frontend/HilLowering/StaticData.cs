using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-006(2), TS-PATTERN-025(8). A derived
    // constructor can acquire an inherited property by assignment.
    // Its place among the declared fields depends on the first write.
    private readonly Dictionary<Class, int> staticData = [];
    private readonly Dictionary<Class, int> staticSymbols = [];

    private static bool TracksStaticWrites(Class c) =>
        !c.IsMadeAnew && (c.Base != null || c.Fields.Any(field => field.IsStatic &&
            (field.Key != null || field.Name.StartsWith("[Symbol.", StringComparison.Ordinal))));

    private IrExpression.GetField StaticProperties(Class receiver)
    {
        var table = library.MapOf(IrType.String, Any);
        if (!staticData.TryGetValue(receiver, out var slot))
        {
            slot = InitialField("<>properties" + fields.Count, library.CollectionNew(table, true));
            staticData.Add(receiver, slot);
        }
        return new(State, slot, table.Type);
    }

    private sealed partial class FunctionLowering
    {
        private void RememberStatic(Class receiver, string name, int slot)
        {
            if (!owner.HasCopies || !TracksStaticWrites(receiver) || name.StartsWith('#')) return;
            if (name.StartsWith("[Symbol.", StringComparison.Ordinal))
            {
                body.AddRange(RememberKey(receiver, Fit(KeyName(name), Any), slot));
                return;
            }
            var table = owner.library.MapOf(IrType.String, Any);
            var value = OwnField(State, slot, owner.fields[slot], here.ToString());
            body.Add(Do(owner.library.MapSet(table, owner.StaticProperties(receiver), Text(name), value)));
        }

        // spec: TS-TOKEN-006(11), TS-PATTERN-025(8). Remember the actual
        // key on the constructor which received the write. As for literal
        // copies, keep symbol keys out of the text dictionary.
        private IrStatement[] RememberKey(Class receiver, IrExpression key, int slot)
        {
            if (!owner.HasCopies) return [];
            var lib = owner.library;
            var data = owner.StaticProperties(receiver);
            var value = Fit(OwnField(State, slot, owner.fields[slot], here.ToString()), Any);
            var text = Do(lib.MapSet(lib.MapOf(IrType.String, Any), data, Fit(key, IrType.String), value));
            if (!owner.CopiesSymbols) return [text];
            var table = lib.MapOf(owner.SymbolType(), Any);
            if (!owner.staticSymbols.TryGetValue(receiver, out var index))
            {
                index = owner.InitialField("<>symbols" + owner.fields.Count, lib.CollectionNew(table));
                owner.staticSymbols.Add(receiver, index);
            }
            var symbols = new IrExpression.GetField(State, index, table.Type);
            return [new IrStatement.If(IsSymbol(key), [
                Do(lib.MapSet(table, symbols, Fit(key, owner.SymbolType()), value)),
                Do(RuntimeLibrary.WeakEntrySet(owner.SymbolCopies(), Fit(data, IrType.Object), Fit(symbols, Any))),
            ], [text])];
        }

        // spec: TS-PATTERN-025(8). Only the selected constructor
        // contributes its own enumerable data, in definition order.
        private IrExpression StaticData(Class c)
        {
            if (TracksStaticWrites(c)) return owner.StaticProperties(c);
            var table = owner.library.MapOf(IrType.String, Any);
            var data = Local("fields", table.Type);
            body.Add(Set(data, owner.library.CollectionNew(table, true)));
            foreach (var field in c.Fields)
            {
                if (!field.IsStatic || field.IsAccessor || field.Name.StartsWith('#')) continue;
                if (owner.localStatics.TryGetValue((c, field.Name), out var local))
                {
                    var scope = ScopeOf(c);
                    Append(field.Name, scope, local, owner.classes[scope.Type.Index].Fields[local]);
                }
                else if (owner.statics.TryGetValue((c, field.Name), out var index))
                    Append(field.Name, State, index, owner.fields[index]);
            }
            return Get(data);

            void Append(string name, IrExpression target, int slot, IrField field)
            {
                var item = OwnField(target, slot, field, here.ToString());
                var put = Do(owner.library.MapSet(table, Get(data), Text(name), Fit(item, Any)));
                body.Add(field.AssignedFlag is not null ?
                    IrCode.If(Defined(target, field), put) : put);
            }
        }
    }
}
