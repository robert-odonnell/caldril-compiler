import type { Member, Value } from "./value.ts";

export class ReadError extends Error {
  readonly offset: number;

  constructor(offset: number, message: string) {
    super(message + " at offset " + String(offset));
    this.name = "ReadError";
    this.offset = offset;
  }
}

const ESCAPES = new Map<string, string>([
  ["n", "\n"],
  ["t", "\t"],
  ['"', '"'],
  ["\\", "\\"],
  ["/", "/"],
]);

// Reads a relaxed JSON: keys may be bare words, and a trailing comma is allowed.
export class Reader {
  private readonly text: string;
  private at = 0;

  constructor(text: string) {
    this.text = text;
  }

  read(): Value {
    const value = this.value();
    this.skipSpace();
    if (this.at < this.text.length) {
      throw new ReadError(this.at, "unexpected '" + this.text[this.at] + "'");
    }
    return value;
  }

  private skipSpace(): void {
    while (this.at < this.text.length) {
      const ch = this.text[this.at];
      if (ch !== " " && ch !== "\n" && ch !== "\t" && ch !== "\r") {
        break;
      }
      this.at++;
    }
  }

  private peek(): string {
    return this.at < this.text.length ? this.text[this.at] : "";
  }

  private expect(ch: string): void {
    this.skipSpace();
    if (this.peek() !== ch) {
      throw new ReadError(this.at, "expected '" + ch + "'");
    }
    this.at++;
  }

  private value(): Value {
    this.skipSpace();
    const ch = this.peek();
    if (ch === "") {
      throw new ReadError(this.at, "unexpected end of text");
    }
    if (ch === "{") {
      return this.object();
    }
    if (ch === "[") {
      return this.array();
    }
    if (ch === '"') {
      return { kind: "string", value: this.string() };
    }
    if (ch === "-" || (ch >= "0" && ch <= "9")) {
      return this.number();
    }
    const word = this.word();
    switch (word) {
      case "true":
        return { kind: "boolean", value: true };
      case "false":
        return { kind: "boolean", value: false };
      case "null":
        return { kind: "null" };
      default:
        throw new ReadError(this.at - word.length, word === "" ? "unexpected '" + ch + "'" : "unknown word " + word);
    }
  }

  private word(): string {
    const start = this.at;
    while (this.at < this.text.length) {
      const ch = this.text[this.at];
      const wordCharacter = (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_" || (ch >= "0" && ch <= "9");
      if (!wordCharacter) {
        break;
      }
      this.at++;
    }
    return this.text.slice(start, this.at);
  }

  private number(): Value {
    const start = this.at;
    if (this.peek() === "-") {
      this.at++;
    }
    while (this.at < this.text.length) {
      const ch = this.text[this.at];
      if (!((ch >= "0" && ch <= "9") || ch === ".")) {
        break;
      }
      this.at++;
    }
    const digits = this.text.slice(start, this.at);
    const value = Number(digits);
    if (Number.isNaN(value)) {
      throw new ReadError(start, "bad number " + digits);
    }
    return { kind: "number", value };
  }

  private string(): string {
    const start = this.at;
    this.at++;
    let out = "";
    for (;;) {
      if (this.at >= this.text.length) {
        throw new ReadError(start, "unterminated string");
      }
      const ch = this.text[this.at++];
      if (ch === '"') {
        return out;
      }
      if (ch === "\\") {
        const escaped = ESCAPES.get(this.peek());
        if (escaped === undefined) {
          throw new ReadError(this.at, "unknown escape");
        }
        out += escaped;
        this.at++;
      } else {
        out += ch;
      }
    }
  }

  private array(): Value {
    this.expect("[");
    const items: Value[] = [];
    for (;;) {
      this.skipSpace();
      if (this.peek() === "]") {
        this.at++;
        return { kind: "array", items };
      }
      items.push(this.value());
      this.skipSpace();
      if (this.peek() === ",") {
        this.at++;
      } else if (this.peek() !== "]") {
        throw new ReadError(this.at, "expected ',' or ']'");
      }
    }
  }

  private object(): Value {
    this.expect("{");
    const members: Member[] = [];
    for (;;) {
      this.skipSpace();
      if (this.peek() === "}") {
        this.at++;
        return { kind: "object", members };
      }
      const keyAt = this.at;
      const key = this.peek() === '"' ? this.string() : this.word();
      if (key === "") {
        throw new ReadError(keyAt, "expected a key");
      }
      if (members.some((member) => member.key === key)) {
        throw new ReadError(keyAt, "duplicate key " + key);
      }
      this.expect(":");
      members.push({ key, value: this.value() });
      this.skipSpace();
      if (this.peek() === ",") {
        this.at++;
      } else if (this.peek() !== "}") {
        throw new ReadError(this.at, "expected ',' or '}'");
      }
    }
  }
}
