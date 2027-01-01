using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-TOKEN-006(11)
    // The description is for display. Equality and table keys use the object's identity.
    private IrType? symbol;
    private IrType SymbolType()
    {
        if (symbol is { } known) return known;
        var index = RuntimeClass("generic-functions.ts", new("OrdinarySymbol", null, [new("description", IrType.String.OrNull())], []));
        symbol = IrType.Of(index);
        return symbol.Value;
    }

    private readonly Dictionary<string, int> symbols = new(StringComparer.Ordinal);

    // Module state is shared by all files of a program and initialized anew in each isolate.
    private IrExpression.GetField SymbolSlot(string name, IrExpression value)
    {
        if (!symbols.TryGetValue(name, out var slot))
            symbols[name] = slot = InitialField("<>" + name, value);
        return new IrExpression.GetField(State, slot, value.Type);
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression.New NewSymbol(IrExpression description) =>
            new IrExpression.New(owner.SymbolType().Index, null, [Fit(description, IrType.String.OrNull())]);

        private IrExpression.GetField WellKnown(string name) => name[7..] switch
        {
            "iterator" or "asyncIterator" or "toPrimitive" or "hasInstance" or "toStringTag" or "species" or
            "unscopables" or "isConcatSpreadable" or "dispose" or "asyncDispose" or "match" or "matchAll" or
            "replace" or "search" or "split" => owner.SymbolSlot(name, NewSymbol(Text(name))),
            _ => throw new NotYetException(name),
        };

        private static IrExpression.GetField Description(IrExpression value) =>
            new IrExpression.GetField(value, 0, IrType.String.OrNull());

        private static IrExpression SymbolText(IrExpression value)
        {
            var text = Description(value);
            return Joined([Text("Symbol("), Cond(Missing(text), Text(""), new IrExpression.Narrow(text, IrType.String)), Text(")")]);
        }

        private IrExpression IsSymbol(IrExpression value) =>
            value.Type.Kind == IrTypeKind.Object || value.Type.NonNull() == owner.symbol
                ? new IrExpression.HasType(value, owner.SymbolType()) : False;

        // Only explicit String and console display ask for a symbol's text.
        private IrExpression ExplicitText(IrExpression value, bool console = false)
        {
            if (value.Type == owner.symbol) return SymbolText(value);
            if (value.Type.NonNull() == owner.symbol) value = Fit(value, Any);
            if (!console && value.Type.Kind is IrTypeKind.Class or IrTypeKind.Shape or IrTypeKind.Array)
                return Interpolate(value);
            if (value.Type.Kind != IrTypeKind.Object) return TextOf(value, console);
            return Cond(IsSymbol(value), SymbolText(new IrExpression.Narrow(value, owner.SymbolType())), console ? TextOf(value, true) : JoinText(value));
        }

        private IrExpression SymbolCall(Op op, string name, IrExpression arg)
        {
            var type = owner.SymbolType();
            if (name == "Symbol")
            {
                if (arg is IrExpression.Null { Which: IrAbsence.Undefined }) return NewSymbol(arg);
                if (arg.Type == IrType.String.OrNull()) return NewSymbol(arg);
                if (arg.Type.Kind is IrTypeKind.String or IrTypeKind.Number or IrTypeKind.Boolean) return NewSymbol(TextOf(arg));
                throw new NotYetException("conversion of a symbol description");
            }
            if (name is "Symbol.toString" or "Symbol.valueOf")
            {
                var value = Fit(Receiver(op.Operands[0]), type);
                return name == "Symbol.valueOf" ? value : SymbolText(value);
            }
            var lib = owner.library;
            var table = lib.MapOf(IrType.String, type);
            // @caldril-difference TSD-094. Share the registry across all linked files.
            var registry = owner.SymbolSlot("Symbol.for", lib.CollectionNew(table));
            if (name == "Symbol.keyFor")
            {
                var value = Fit(arg, type);
                var description = Description(value);
                var found = lib.MapGet(table, registry, Fit(description, IrType.String), Presence.OrAbsent);
                return Cond(And(Not(Missing(description)), Eq(found, value)), description, new IrExpression.Null(description.Type));
            }
            if (name == "Symbol.for" && arg.Type == IrType.String)
            {
                var fresh = Local("symbol", type);
                return Cond(lib.CollectionHas(table, registry, arg),
                    Fit(lib.MapGet(table, registry, arg, Presence.OrAbsent), type),
                    new IrExpression.Sequence([Set(fresh, NewSymbol(arg)), Do(lib.MapSet(table, registry, arg, Get(fresh)))], Get(fresh)));
            }
            throw new NotYetException(name);
        }
    }
}
