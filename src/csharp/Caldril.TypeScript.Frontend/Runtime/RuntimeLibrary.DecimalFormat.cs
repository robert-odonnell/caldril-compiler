using Caldril.Backend.Ir;

namespace Caldril.TypeScript.Runtime;

// A number's text in a radix and in fixed, exponential and precision notation
// (03-profile.md section 6). The text is made in TypeScript, the runtime library's number.ts
// (34-runtime-library-in-typescript.md, section 16): the exact decimal expansion of the
// binary64 value, rounded half away from zero, with no host formatting.
public sealed partial class RuntimeLibrary
{
    // x.toString(radix). The radix must be an integer from 2 to 36, and a finite x with a
    // fraction has text in radix 10 only. Radix 10, and NaN and the infinities in any radix,
    // are the number's ordinary text (number.ts radixText).
    public IrExpression RadixText(IrExpression value, IrExpression radix) =>
        Export("Number.toString", "number.ts", "radixText", IrType.String, value, radix);

    // x.toFixed(digits), x.toExponential(digits) and x.toPrecision(digits), named by `method`.
    // The digits must be an integer from 0 to 100, or from 1 to 100 for toPrecision; the text
    // is the export of the same name (number.ts).
    public IrExpression FormatNumber(string method, IrExpression value, IrExpression digits)
    {
        if (method is not ("toFixed" or "toExponential" or "toPrecision"))
            throw new ArgumentException($"Number.{method} is not a decimal notation.", nameof(method));
        return Export("Number." + method, "number.ts", method, IrType.String, value, digits);
    }
}
