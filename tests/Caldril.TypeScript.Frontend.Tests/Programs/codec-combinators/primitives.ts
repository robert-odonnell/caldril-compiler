import { Codec, ValueError } from "./core.ts";
import type { Reader } from "./core.ts";

function isDigit(char: string): boolean {
  return char >= "0" && char <= "9";
}

function readInt(reader: Reader): number {
  const start = reader.offset;
  const negative = reader.accept("-");
  const digits = reader.takeWhile(isDigit);
  if (digits === "") {
    return reader.fail(`expected an integer but found ${reader.found()}`);
  }
  if (digits.length > 1 && digits.startsWith("0")) {
    return reader.fail("an integer has no leading zeros", start);
  }
  if (digits.length > 15) {
    return reader.fail(`an integer has at most 15 digits, not ${digits.length}`, start);
  }
  const magnitude = Number(digits);
  return negative && magnitude !== 0 ? -magnitude : magnitude;
}

/** Whole numbers in decimal: `0`, `42`, `-7`. */
export function int(): Codec<number> {
  const write = (value: number, out: string[]): void => {
    if (!Number.isInteger(value) || Math.abs(value) >= 1e15) {
      throw new ValueError(`${value} is not a whole number of at most 15 digits`);
    }
    out.push(value === 0 ? "0" : String(value));
  };
  return new Codec(write, readInt, () => "int");
}

/** What follows the backslash, and the character it stands for. */
const ESCAPES: readonly [string, string][] = [["\\", "\\"], ["\"", "\""], ["n", "\n"], ["t", "\t"]];

function readText(reader: Reader): string {
  const start = reader.offset;
  if (!reader.accept("\"")) {
    return reader.fail(`expected a string but found ${reader.found()}`);
  }
  const chars: string[] = [];
  while (!reader.accept("\"")) {
    const char = reader.take();
    const letter = char === "\\" ? reader.take() : "";
    const escape = ESCAPES.find((pair) => pair[0] === letter);
    if (char === "" || (char === "\\" && letter === "")) {
      return reader.fail("the string is never closed", start);
    }
    if (char === "\\" && escape === undefined) {
      return reader.fail(`unknown escape '\\${letter}'`, reader.offset - 2);
    }
    chars.push(escape === undefined ? char : escape[1]);
  }
  return chars.join("");
}

/** Text in double quotes, with backslash, quote, line feed and tab escaped. */
export function text(): Codec<string> {
  const write = (value: string, out: string[]): void => {
    out.push("\"");
    for (const char of value) {
      const escape = ESCAPES.find((pair) => pair[1] === char);
      out.push(escape === undefined ? char : `\\${escape[0]}`);
    }
    out.push("\"");
  };
  return new Codec(write, readText, () => "string");
}

/** `T` or `F`. */
export function bool(): Codec<boolean> {
  const read = (reader: Reader): boolean => {
    if (reader.accept("T")) {
      return true;
    }
    return reader.accept("F") ? false : reader.fail(`expected T or F but found ${reader.found()}`);
  };
  return new Codec((value, out) => out.push(value ? "T" : "F"), read, () => "bool");
}
