import { Parser, between, choice, lazy, literal, located, not, position, satisfy, seq3, span } from "./parser.ts";

export type Value =
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "string"; readonly value: string }
  | { readonly kind: "bool"; readonly value: boolean }
  | { readonly kind: "list"; readonly items: readonly Value[] }
  | { readonly kind: "section"; readonly entries: readonly Entry[] };

export interface Entry {
  readonly key: string;
  readonly offset: number;
  readonly value: Value;
}

/** A well-formed file that says something inconsistent, such as one key twice in a section. */
export class ConfigError extends Error {
  readonly key: string;
  readonly line: number;

  constructor(message: string, key: string, line: number) {
    super(message);
    this.name = "ConfigError";
    this.key = key;
    this.line = line;
  }
}

export function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

export function isWordChar(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || isDigit(ch) || ch === "_" || ch === "-";
}

function isHexDigit(ch: string): boolean {
  return isDigit(ch) || (ch >= "a" && ch <= "f") || (ch >= "A" && ch <= "F");
}

/** White space and `#` comments. Never fails. */
function blanks(): Parser<number> {
  return new Parser<number>((source, at) => {
    const text = source.text;
    let next = at;
    while (next < text.length) {
      const ch = text[next];
      if (ch === "#") {
        while (next < text.length && text[next] !== "\n") {
          next++;
        }
      } else if (ch === " " || ch === "\n" || ch === "\t") {
        next++;
      } else {
        break;
      }
    }
    return { ok: true, value: next - at, next };
  });
}

function escapeCode(): Parser<string> {
  const simple = choice([
    literal("n").map(() => "\n"),
    literal("t").map(() => "\t"),
    literal('"'),
    literal("\\"),
  ]);
  const hex = satisfy("hex digit", isHexDigit);
  const unicode = literal("u")
    .andThen(seq3(hex, hex, hex).andThen(hex))
    .map((pair) => pair[1])
    .map(([[a, b, c], d]) => String.fromCodePoint(parseInt(a + b + c + d, 16)));
  return simple.or(unicode).label("escape code");
}

function stringLiteral(): Parser<string> {
  const plain = span("string character", 1, (ch) => ch !== '"' && ch !== "\\" && ch !== "\n");
  const escaped = literal("\\").andThen(escapeCode()).map((pair) => pair[1]);
  const body = plain.or(escaped).many().map((pieces) => pieces.join(""));
  return between(literal('"'), body, literal('"'));
}

function numberLiteral(): Parser<number> {
  const digits = span("digit", 1, isDigit);
  const fraction = literal(".").andThen(digits).map(([dot, decimals]) => dot + decimals);
  return seq3(literal("-").optional(), digits, fraction.optional())
    .map(([sign, whole, decimals]) => Number((sign ?? "") + whole + (decimals ?? "")))
    .map((n) => (n === 0 ? 0 : n));
}

export interface ConfigGrammar {
  readonly file: Parser<Entry[]>;
  readonly value: Parser<Value>;
}

export function buildGrammar(): ConfigGrammar {
  const ws = blanks();
  const token = <T>(parser: Parser<T>): Parser<T> => parser.skip(ws);
  const symbol = (text: string): Parser<string> => token(literal(text));
  const wordEnd = not(satisfy("word character", isWordChar), "end of word");
  const keyword = (text: string): Parser<string> => token(literal(text).skip(wordEnd));

  const key = token(span("key", 1, isWordChar));
  const value: Parser<Value> = lazy(() => choice([number, text, bool, list, section]));
  const entries: Parser<Entry[]> = lazy(() => entry.many());

  const number = token(numberLiteral())
    .map((n): Value => ({ kind: "number", value: n }))
    .label("number");
  const text = token(stringLiteral())
    .map((s): Value => ({ kind: "string", value: s }))
    .label("string");
  const bool = keyword("true")
    .or(keyword("false"))
    .map((word): Value => ({ kind: "bool", value: word === "true" }))
    .label("boolean");
  const list = between(symbol("["), value.sepBy(symbol(",")), symbol("]"))
    .map((items): Value => ({ kind: "list", items }))
    .label("list");
  const section = between(symbol("{"), entries, symbol("}"))
    .map((inner): Value => ({ kind: "section", entries: inner }))
    .label("section");

  const assigned = symbol("=").andThen(value).map((pair) => pair[1]);
  const entry = located(key)
    .andThen(assigned.or(section))
    .map(([[offset, name], bound]): Entry => ({ key: name, offset, value: bound }));

  return { file: ws.andThen(entries).map((pair) => pair[1]), value: ws.andThen(value).map((pair) => pair[1]) };
}

function checkKeys(entries: readonly Entry[], text: string, where: string): void {
  const seen = new Map<string, number>();
  for (const entry of entries) {
    const path = where === "" ? entry.key : `${where}.${entry.key}`;
    const earlier = seen.get(entry.key);
    if (earlier !== undefined) {
      const [line] = position(text, entry.offset);
      const [first] = position(text, earlier);
      throw new ConfigError(`'${path}' is defined twice (first on line ${first})`, path, line);
    }
    seen.set(entry.key, entry.offset);
    checkValue(entry.value, text, path);
  }
}

function checkValue(value: Value, text: string, where: string): void {
  if (value.kind === "section") {
    checkKeys(value.entries, text, where);
  } else if (value.kind === "list") {
    value.items.forEach((item, index) => checkValue(item, text, `${where}[${index}]`));
  }
}

/** Parses a configuration file into its root section. */
export function loadConfig(grammar: ConfigGrammar, text: string): Value {
  const entries = grammar.file.parse(text);
  checkKeys(entries, text, "");
  return { kind: "section", entries };
}
