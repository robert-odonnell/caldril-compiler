using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<string, int> globalConversions = new(StringComparer.Ordinal);

    private int LibrarySlot(string name, IrExpression value) =>
        globalConversions[name] = InitialField("<>" + name, value);

    private sealed partial class FunctionLowering
    {
        // Keep a single identity per global. A callback gets the same conversions
        // as an explicit call, including the radix passed to parseInt as its index.
        private IrExpression.GetField Conversion(string name)
        {
            if (owner.globalConversions.TryGetValue(name, out var slot))
                return new IrExpression.GetField(State, slot, owner.fields[slot].Type);
            var worker = new FunctionLowering(owner, function) { here = here };
            var bodyId = owner.Reserve();
            var env = owner.classes.Count;
            // The constructor value and the instance have distinct layouts.
            owner.classes.Add(new("<>convert." + name, null, [], [], ClosureBody: bodyId));
            worker.Local("this", IrType.Of(env));
            var input = name is "Date.UTC" or "Array.of" ? IrType.ArrayOf(Any) : Any;
            IrExpression argument = name is "Date" or "Date.now" ? new IrExpression.Null(Any) :
                Get(input.IsArray ? worker.Pack(input, "value") : worker.Local("value", input));
            var result = name switch
            {
                "Math.sumPrecise" => owner.library.SumPrecise(worker.Collect(argument, IrType.ArrayOf(IrType.Number))),
                _ when IsError(name) => worker.Error(name, [argument]),
                "Number" => worker.OpenNumber(argument),
                "Boolean" => Truth(argument),
                "isFinite" => owner.library.IsFinite(worker.OpenNumber(argument)),
                "isNaN" => owner.library.IsNaN(worker.OpenNumber(argument)),
                "Object.is" => worker.SameValue(argument, Get(worker.Local("other", Any))),
                // spec: TS-LIBRARY-001(16), TS-NUMBER-009
                "encodeURI" or "decodeURI" or "encodeURIComponent" or "decodeURIComponent" =>
                    worker.UriText(worker.TextOf(argument), name),
                "Number.isInteger" or "Number.isSafeInteger" or "Number.isFinite" or "Number.isNaN" =>
                    And(Is(argument, IrTypeOfKind.Number), NumberPredicate(name, new IrExpression.Narrow(argument, IrType.Number))),
                // spec: TS-FUNCTION-009(20). The rest pack is a
                // fresh list with the supplied arguments in order.
                "Array.of" => argument,
                "Object.values" or "Object.keys" or "Object.entries" => worker.Enumerate(name, argument,
                    IrType.ArrayOf(name == "Object.keys" ? IrType.String : name == "Object.entries" ? IrType.ArrayOf(Any) : Any)),
                "Array.isArray" => worker.ArrayTest(argument),
                "Date" => worker.CurrentDateText(),
                "Date.now" => worker.WallTime(),
                "Date.parse" => worker.ParseDate(worker.TextOf(argument)),
                "Date.UTC" => worker.UtcPack(argument),
                "JSON.parse" => worker.ParseAlias(argument, Get(worker.Local("reviver", Any))),
                "JSON.stringify" => worker.JsonOptions(argument, Get(worker.Local("replacer", Any)), Get(worker.Local("space", Any))),
                "String" => worker.ExplicitText(argument),
                "BigInt" => worker.OpenBig(argument),
                "parseFloat" => owner.library.ParseFloat(worker.TextOf(argument)),
                "parseInt" => owner.RuntimeCall("number.ts", "parseInteger", IrType.Number,
                    [worker.TextOf(argument), worker.OpenNumber(Get(worker.Local("radix", Any))), True]),
                _ => throw new NotYetException("conversion " + name),
            };
            var parameters = name switch
            {
                "Date" or "Date.now" => 0, "JSON.stringify" => 3, "parseInt" or "Object.is" or "JSON.parse" => 2, _ => 1,
            };
            var signature = owner.Signature([.. Enumerable.Repeat(input, parameters)], result.Type, name is "Date.UTC" or "Array.of");
            worker.body.Add(Return(result));
            owner.functions[bodyId] = new IrFunction("<>" + name, IrFunctionKind.Closure, env, parameters,
                [.. worker.locals], result.Type, [.. worker.body]);
            if (name is "Number" or "String" or "Boolean") owner.MarkConversion(name, env);
            if (IsError(name)) owner.RegisterErrorConstructor(name, env, here);
            slot = owner.LibrarySlot(name, new IrExpression.Closure(env, [], signature.Index));
            return new IrExpression.GetField(State, slot, signature);
        }

        // spec: TS-LIBRARY-001(16). Reject a lone surrogate before
        // converting to bytes so the program can catch the URIError.
        private IrExpression UriText(IrExpression value, string name)
        {
            if (!name.StartsWith("encode", StringComparison.Ordinal)) return owner.library.UriText(value, name);
            var text = Local("text", IrType.String);
            var message = Text("URI malformed");
            var error = Fit(Error("URIError", [message]), IrType.Of(owner.ErrorClass("Error")));
            return new IrExpression.Sequence([
                Set(text, value),
                IrCode.If(Ne(Get(text), WellFormed(Get(text))), new IrStatement.Throw(message, error)),
            ], owner.library.UriText(Get(text), name));
        }

        private IrExpression NumberPredicate(string name, IrExpression value) => name switch
        {
            "Number.isInteger" => owner.library.IsInteger(value),
            "Number.isSafeInteger" => owner.library.IsSafeInteger(value),
            "Number.isFinite" => owner.library.IsFinite(value),
            _ => owner.library.IsNaN(value),
        };

        private IrExpression OpenBig(IrExpression value)
        {
            var n = new IrExpression.Narrow(value, IrType.Number);
            RangeError(And(Is(value, IrTypeOfKind.Number), Not(owner.library.IsInteger(n))), "Invalid integer");
            var message = Text("Expected integer");
            var valid = Or(Or(Is(value, IrTypeOfKind.Boolean), Is(value, IrTypeOfKind.Number)),
                Or(Is(value, IrTypeOfKind.String), Is(value, IrTypeOfKind.BigInt)));
            body.Add(IrCode.If(Not(valid), owner.TypeError(message)));
            return Cond(Is(value, IrTypeOfKind.BigInt), new IrExpression.Narrow(value, IrType.BigInt),
                Cond(Is(value, IrTypeOfKind.String), Big("fromText", new IrExpression.Narrow(value, IrType.String)),
                    Big("fromNumber", Cond(Is(value, IrTypeOfKind.Number), n, Cond(Truth(value), Num(1), Num(0))))));
        }
    }
}
