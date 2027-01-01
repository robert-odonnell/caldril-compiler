using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using Table = Caldril.TypeScript.Runtime.RuntimeLibrary.Collection;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-LIBRARY-011(26)
        // A dictionary and a map can share a layout. Only the dictionary
        // has property names and puts its numeric keys first.
        private IrExpression ShowTable(Table table, IrExpression target, int depth)
        {
            var prefix = Joined([Text(table.Name + "("), NumberText(RuntimeLibrary.CollectionSize(table, target)), Text(") ")]);
            var dictionary = table.IsMap && table.Key == IrType.String ? RuntimeLibrary.IsDictionary(target) : False;
            if (depth == 4) return Cond(dictionary, Text("{...}"), Concat(prefix, Text("{...}")));
            var lib = owner.library;
            var keys = Local("keys", IrType.ArrayOf(table.Key));
            var parts = Local("parts", IrType.ArrayOf(IrType.String));
            var at = Local("index", IrType.Number);
            var key = At(Get(keys), Get(at));
            var name = ShowOpen(key, depth + 1);
            List<IrStatement> read = [Set(keys, lib.CollectionKeys(table, target)), Set(at, Num(0)), Set(parts, ArrayOf(IrType.String))];
            if (table.IsMap)
            {
                var values = Local("values", IrType.ArrayOf(table.Value));
                read.Add(Set(values, lib.MapValues(table, target)));
                var entry = Joined([name, Text(" => "), ShowOpen(At(Get(values), Get(at)), depth + 1)]);
                if (table.Key == IrType.String)
                {
                    read.Add(IrCode.If(dictionary, Set(keys, Ordered(Get(keys)))));
                    var member = lib.MapGet(table, target, key, Presence.OrAbsent);
                    name = Cond(dictionary, Joined([Label(key), Text(": "), ShowOpen(member, depth + 1)]), entry);
                }
                else name = entry;
            }
            read.Add(While(Lt(Get(at), Length(Get(keys))),
                Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, name))),
                Set(at, Add(Get(at), Num(1)))));
            var text = Cond(Eq(Length(Get(parts)), Num(0)), Text("{}"),
                Joined([Text("{ "), lib.ArrayJoin(Get(parts), Text(", ")), Text(" }")]));
            return new IrExpression.Sequence([.. read], Concat(Cond(dictionary, Text(""), prefix), text));
        }

        private IrExpression.Sequence Label(IrExpression key)
        {
            var plain = Local("plain", IrType.Boolean);
            var i = Local("i", IrType.Number);
            var unit = Local("unit", IrType.Number);
            IrExpression Between(char a, char b) => And(Ge(Get(unit), Num(a)), Le(Get(unit), Num(b)));
            var identifier = Or(Or(Between('A', 'Z'), Between('a', 'z')), Or(Or(Eq(Get(unit), Num('$')), Eq(Get(unit), Num('_'))),
                And(Gt(Get(i), Num(0)), Between('0', '9'))));
            return new IrExpression.Sequence([
                Set(i, Num(0)), Set(plain, Ne(ByteLength(key), Num(0))),
                While(And(Get(plain), Lt(Get(i), RuntimeLibrary.UnitLength(key))),
                    Set(unit, owner.library.UnitCharCodeAt(key, Get(i))),
                    IrCode.If(Gt(Get(unit), Num(127)), new IrStatement.Trap(TrapCode.TypeMismatch, "Unclassified property name")),
                    Set(plain, identifier), Set(i, Add(Get(i), Num(1))))], Cond(Get(plain), key, DisplayString(key, 1)));
        }
    }
}
