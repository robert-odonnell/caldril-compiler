import { Ascii } from "./ascii.ts";
import { List } from "./list.ts";
import { convert, style, words } from "./identifiers.ts";
import type { Style } from "./identifiers.ts";
import { hexValue, isIdentifierPart, isIdentifierStart, scan, ScanError } from "./scanner.ts";
import type { Token, TokenKind } from "./scanner.ts";

const SOURCE = `# checksum of a packet
let MAX_RETRIES = 0x1F
fn checkSum(packetBytes, seed_value) -> int {
  let total = seed_value + 0xff00
  while total >= 65536 { total -= 65521 }   # fold
  if packetBytes != "" && total <= 3.75 { return true }
  return parseHTTPHeader2(total, "x-len")
}
`;

function toArray<T>(list: List<T>): T[] {
  const out: T[] = [];
  for (let i = 0; i < list.length(); i++) {
    out.push(list.get(i));
  }
  return out;
}

const tokens = toArray(scan(SOURCE));
console.log("tokens: " + String(tokens.length));

console.log("-- by kind");
const kinds: TokenKind[] = ["keyword", "identifier", "integer", "hex", "float", "string", "punctuation", "comment"];
for (const kind of kinds) {
  const ofKind = tokens.filter((token) => token.kind === kind);
  const distinct = new List<string>();
  for (const token of ofKind) {
    if (!distinct.contains(token.text)) {
      distinct.add(token.text);
    }
  }
  console.log(kind.padEnd(12) + String(ofKind.length).padStart(3) + "  " + toArray(distinct).join(" "));
}

console.log("-- line 6");
for (const token of tokens.filter((t) => t.line === 6)) {
  console.log("  " + String(token.line) + ":" + String(token.column).padEnd(3) + token.kind.padEnd(12) + token.text);
}

console.log("-- literals");
const hexes = tokens.filter((token) => token.kind === "hex");
console.log(hexes.map((token) => token.text + " = " + String(hexValue(token.text))).join(", "));
const numbers = tokens.filter((token) => token.kind === "integer" || token.kind === "float");
console.log("decimal sum: " + String(numbers.reduce((sum, token) => sum + Number(token.text), 0)));

console.log("-- identifier styles");
const identifiers: string[] = [];
for (const token of tokens) {
  if (token.kind === "identifier" && !identifiers.includes(token.text)) {
    identifiers.push(token.text);
  }
}
for (const name of identifiers) {
  console.log(
    name.padEnd(18) + style(name).padEnd(16) + words(name).join(" ").padEnd(22) + convert(name, "snake_case").padEnd(22) + convert(name, "camelCase"),
  );
}
const targets: Style[] = ["camelCase", "PascalCase", "snake_case", "SCREAMING_SNAKE"];
for (const name of ["XMLHttpRequest", "user_id2", "__private__", "ISO8601Date", "a"]) {
  console.log(name.padEnd(15) + targets.map((target) => convert(name, target)).join("  "));
}

console.log("-- character classes");
const ascii = Ascii;
const classes = { upper: 0, lower: 0, digit: 0, hex: 0, space: 0, other: 0 };
for (const ch of SOURCE) {
  const c = ch.codePointAt(0) ?? 0;
  if (ascii.isAsciiUpper(c)) {
    classes.upper++;
  } else if (ascii.isAsciiLower(c)) {
    classes.lower++;
  } else if (ascii.isAsciiDigit(c)) {
    classes.digit++;
  } else if (ascii.isAsciiWhitespace(c)) {
    classes.space++;
  } else {
    classes.other++;
  }
  if (ascii.isAsciiHexDigit(c)) {
    classes.hex++;
  }
}
console.log(
  "upper " + String(classes.upper) + ", lower " + String(classes.lower) + ", digits " + String(classes.digit) + ", spaces " +
    String(classes.space) + ", other " + String(classes.other) + ", hex digits " + String(classes.hex),
);
console.log("identifier starts in '_a9Z-é ': " + Array.from("_a9Z-é ").map((ch) => (isIdentifierStart(ch) ? "y" : "n")).join(""));
console.log("identifier parts in  '_a9Z-é ': " + Array.from("_a9Z-é ").map((ch) => (isIdentifierPart(ch) ? "y" : "n")).join(""));

console.log("-- errors");
for (const bad of ['let s = "open', "x = 0x", "n = 12abc", "price = 3 € each", "ok = 1\n\n  bad = 0xZZ", 'a = "two\nlines"']) {
  try {
    const scanned: List<Token> = scan(bad);
    console.log("scanned " + String(scanned.length()) + " tokens");
  } catch (error) {
    if (error instanceof ScanError) {
      console.log(error.message + " (line " + String(error.line) + ")");
    } else {
      throw error;
    }
  }
}
console.log("empty source: " + String(scan("").length()) + " tokens; only spaces: " + String(scan("  \n\t ").length()));
