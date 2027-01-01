import { RangeError, SyntaxError } from "./errors.ts";
import { isInteger } from "./math.ts";

// An intrinsic that gives no result gives undefined.
/** @intrinsic bigint_parse */
declare function bigintParse(text: string, radix: number): bigint | number;
/** @intrinsic bigint_from_f64 */
declare function bigintFromNumber(value: number): bigint | undefined;
/** @intrinsic bigint_format */
declare function bigintFormat(value: bigint, radix: number): string | undefined;
/** @intrinsic bigint_unary */
declare function bigintUnary(value: bigint, operation: number): bigint | undefined;
/** @intrinsic bigint_binary */
declare function bigintBinary(left: bigint, right: bigint, operation: number): bigint | undefined;
/** @intrinsic bigint_narrow */
declare function bigintNarrow(width: number, value: bigint, signedResult: boolean): bigint | undefined;

// INTRINSIC-011(2). Turn a domain error into the program's ordinary Error
// object. A failed VM budget or invalid operand remains a VM trap.
export function parse(text: string): bigint {
    const result = bigintParse(text, 0);
    if (typeof result === "bigint") return result;
    if (result === 2) throw new SyntaxError("Invalid bigint text.");
    throw new RangeError("Bigint magnitude too large.");
}

// The HIL uses the same message for an invalid number and invalid text.
export function fromText(text: string): bigint {
    const result = bigintParse(text, 0);
    if (typeof result === "bigint") return result;
    if (result === 2) throw new SyntaxError("Invalid integer");
    throw new RangeError("Bigint magnitude too large.");
}

export function fromNumber(value: number): bigint {
    const result = bigintFromNumber(value);
    if (result === undefined) throw new RangeError("BigInt requires a finite integer.");
    return result;
}

export function format(value: bigint, radix: number): string {
    const result = isInteger(radix) ? bigintFormat(value, radix) : undefined;   // TS-BIGINT-006(2): the VM drops a fraction
    if (result === undefined) throw new RangeError("Bigint radix must be an integer from 2 through 36.");
    return result;
}

export function unary(value: bigint, operation: number): bigint {
    const result = bigintUnary(value, operation);
    if (result === undefined) throw new RangeError("Bigint magnitude too large.");
    return result;
}

export function binary(left: bigint, right: bigint, operation: number): bigint {
    const result = bigintBinary(left, right, operation);
    if (result !== undefined) return result;
    // The operation numbers are Lowerer.BigInt.cs's: 3 is /, 4 is %, 5 is **.
    if (operation === 3 || operation === 4) throw new RangeError("Division by zero.");
    if (operation === 5 && right < 0n) throw new RangeError("A bigint exponent must not be negative.");
    throw new RangeError("Bigint magnitude too large.");
}

export function narrow(width: number, value: bigint, signedResult: boolean): bigint {
    const result = bigintNarrow(width, value, signedResult);
    if (result === undefined) throw new RangeError("Bigint width or result outside its range.");
    return result;
}

// BigInt as a function value, as number.ts holds Number.
function bigintConversion(value: bigint | number | string | boolean): bigint {
    if (typeof value === "bigint") return value;
    if (typeof value === "string") return parse(value);
    if (typeof value === "boolean") return fromNumber(value ? 1 : 0);
    return fromNumber(value);
}
export function bigintValue(): typeof bigintConversion { return bigintConversion; }
