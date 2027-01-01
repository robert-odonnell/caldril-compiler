import type { Field, Json } from "./value.ts";

export class JsonSyntaxError extends Error {
  readonly offset: number;

  constructor(message: string, offset: number) {
    super(`${message} at offset ${offset}`);
    this.offset = offset;
  }
}

export function parse(text: string): Json {
  let pos = 0;

  const fail = (message: string): never => {
    throw new JsonSyntaxError(message, pos);
  };

  const skipSpace = (): void => {
    while (pos < text.length && " \n\r\t".includes(text[pos])) {
      pos++;
    }
  };

  const expect = (literal: string): void => {
    if (text.slice(pos, pos + literal.length) !== literal) {
      fail(`expected '${literal}'`);
    }
    pos += literal.length;
  };

  const parseString = (): string => {
    expect('"');
    let out = "";
    while (true) {
      if (pos >= text.length) {
        fail("unterminated string");
      }
      const ch = text[pos++];
      if (ch === '"') {
        return out;
      }
      if (ch !== "\\") {
        out += ch;
        continue;
      }
      const escape = text[pos++];
      switch (escape) {
        case "n":
          out += "\n";
          break;
        case "t":
          out += "\t";
          break;
        case "r":
          out += "\r";
          break;
        case '"':
          out += '"';
          break;
        case "\\":
          out += "\\";
          break;
        case "/":
          out += "/";
          break;
        case "u": {
          const code = parseInt(text.slice(pos, pos + 4), 16);
          if (Number.isNaN(code)) {
            fail("bad unicode escape");
          }
          out += String.fromCodePoint(code);
          pos += 4;
          break;
        }
        default:
          fail(`bad escape '\\${escape}'`);
      }
    }
  };

  const parseNumber = (): Json => {
    const start = pos;
    while (pos < text.length && "+-0123456789.eE".includes(text[pos])) {
      pos++;
    }
    const value = Number(text.slice(start, pos));
    if (start === pos || Number.isNaN(value)) {
      pos = start;
      fail("bad number");
    }
    return { kind: "number", value };
  };

  const parseValue = (): Json => {
    skipSpace();
    const ch = text[pos];
    if (ch === "{") {
      pos++;
      const fields: Field[] = [];
      skipSpace();
      if (text[pos] === "}") {
        pos++;
        return { kind: "object", fields };
      }
      while (true) {
        skipSpace();
        const key = parseString();
        skipSpace();
        expect(":");
        fields.push({ key, value: parseValue() });
        skipSpace();
        if (text[pos] === ",") {
          pos++;
        } else {
          expect("}");
          return { kind: "object", fields };
        }
      }
    }
    if (ch === "[") {
      pos++;
      const items: Json[] = [];
      skipSpace();
      if (text[pos] === "]") {
        pos++;
        return { kind: "array", items };
      }
      while (true) {
        items.push(parseValue());
        skipSpace();
        if (text[pos] === ",") {
          pos++;
        } else {
          expect("]");
          return { kind: "array", items };
        }
      }
    }
    if (ch === '"') {
      return { kind: "string", value: parseString() };
    }
    if (ch === "t") {
      expect("true");
      return { kind: "bool", value: true };
    }
    if (ch === "f") {
      expect("false");
      return { kind: "bool", value: false };
    }
    if (ch === "n") {
      expect("null");
      return { kind: "null" };
    }
    return parseNumber();
  };

  const value = parseValue();
  skipSpace();
  if (pos < text.length) {
    fail("unexpected trailing text");
  }
  return value;
}
