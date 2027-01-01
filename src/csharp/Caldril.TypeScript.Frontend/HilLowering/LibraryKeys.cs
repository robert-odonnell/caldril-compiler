using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-OBJECT-004(3). The right operand of in includes
    // the prototype. These names need no own storage on an instance.
    private static readonly string[] ArrayNames =
    [
        "at", "concat", "copyWithin", "entries", "every", "fill", "filter", "find", "findIndex", "findLast",
        "findLastIndex", "flat", "flatMap", "forEach", "includes", "indexOf", "join", "keys", "lastIndexOf",
        "map", "pop", "push", "reduce", "reduceRight", "reverse", "shift", "slice", "some", "sort", "splice",
        "toReversed", "toSorted", "toSpliced", "unshift", "values", "with",
    ];
    private static readonly string[] PatternNames =
    [
        "lastIndex", "source", "flags", "dotAll", "global", "hasIndices", "ignoreCase", "multiline", "sticky",
        "unicode", "unicodeSets", "exec", "test",
    ];
    private static readonly string[] DateNames =
    [
        "getTime", "setTime", "getTimezoneOffset", "toUTCString", "toISOString", "toDateString", "toTimeString",
        "toLocaleTimeString", "toLocaleDateString", "getYear", "setYear", "toGMTString", "toJSON",
        .. from part in new[] { "FullYear", "Month", "Date", "Hours", "Minutes", "Seconds", "Milliseconds", "Day" }
           from prefix in new[] { "get", "getUTC", "set", "setUTC" }
           where part != "Day" || prefix[0] == 'g'
           select prefix + part,
    ];

    private sealed partial class FunctionLowering
    {
        private IrExpression LibraryHas(IrExpression key, string[] names)
        {
            if (key is IrExpression.String text)
                return names.Contains(text.Text) || ObjectPrototype.Contains(text.Text) ? True : False;
            var actual = Local("name", IrType.String);
            return new IrExpression.Let(actual, key, names.Aggregate(PrototypeKey(Get(actual)),
                (test, name) => Or(test, Eq(Get(actual), Text(name)))));
        }
    }
}
