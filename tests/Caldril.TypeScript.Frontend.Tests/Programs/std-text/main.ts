import { Ascii } from "./ascii.ts";

const ascii = Ascii;

interface CharacterClasses {
  letters: number;
  upper: number;
  digits: number;
  spaces: number;
  other: number;
}

function classify(text: string): CharacterClasses {
  const classes: CharacterClasses = { letters: 0, upper: 0, digits: 0, spaces: 0, other: 0 };
  for (const ch of text) {
    const code = ch.codePointAt(0) ?? 0;
    if (code > 127) {
      classes.other++;
    } else if (ascii.isAsciiAlpha(code)) {
      classes.letters++;
      if (ascii.isAsciiUpper(code)) {
        classes.upper++;
      }
    } else if (ascii.isAsciiDigit(code)) {
      classes.digits++;
    } else if (ascii.isAsciiWhitespace(code)) {
      classes.spaces++;
    } else {
      classes.other++;
    }
  }
  return classes;
}

function caesar(text: string, shift: number): string {
  let out = "";
  for (const ch of text) {
    const code = ch.codePointAt(0) ?? 0;
    if (code <= 127 && ascii.isAsciiUpper(code)) {
      out += String.fromCodePoint(65 + ((code - 65 + shift + 26) % 26));
    } else if (code <= 127 && ascii.isAsciiLower(code)) {
      out += String.fromCodePoint(97 + ((code - 97 + shift + 26) % 26));
    } else {
      out += ch;
    }
  }
  return out;
}

function entropy(text: string): number {
  const counts = new Map<string, number>();
  let total = 0;
  for (const ch of text) {
    counts.set(ch, (counts.get(ch) ?? 0) + 1);
    total++;
  }
  let bits = 0;
  for (const count of counts.values()) {
    const p = count / total;
    bits -= p * Math.log2(p);
  }
  return bits;
}

function isHexColour(text: string): boolean {
  if (text.length !== 7 || !text.startsWith("#")) {
    return false;
  }
  for (const ch of text.slice(1)) {
    if (!ascii.isAsciiHexDigit(ch.codePointAt(0) ?? 0)) {
      return false;
    }
  }
  return true;
}

function slug(text: string): string {
  let out = "";
  let pendingDash = false;
  for (const ch of text) {
    const code = ch.codePointAt(0) ?? 0;
    if (code <= 127 && ascii.isAsciiAlnum(code)) {
      if (pendingDash && out.length > 0) {
        out += "-";
      }
      out += ch.toLowerCase();
      pendingDash = false;
    } else {
      pendingDash = true;
    }
  }
  return out;
}

const samples = ["Hello, World 2024!", "  tabs\tand\nnewlines  ", "Ünïcödé is not ASCII", "R2-D2 & C-3PO"];
for (const sample of samples) {
  const c = classify(sample);
  console.log(`${quoted(sample)}: ${c.letters} letters (${c.upper} upper), ${c.digits} digits, ${c.spaces} spaces, ${c.other} other`);
}

function quoted(text: string): string {
  return '"' + text.split("\n").join("\\n").split("\t").join("\\t") + '"';
}

const secret = caesar("The Quick Brown Fox, 1999.", 3);
console.log(`caesar +3: ${secret}`);
console.log(`caesar -3: ${caesar(secret, -3)}`);
console.log(`rot13 twice: ${caesar(caesar("Caldril VM", 13), 13)}`);

for (const text of ["aaaa", "abab", "abcd", "hello world", "the quick brown fox jumps over the lazy dog"]) {
  console.log(`entropy of "${text}": ${Math.round(entropy(text) * 1000) / 1000} bits`);
}
console.log(["#ff8800", "#FF88zz", "ff8800", "#12345", "#a1B2c3"].map((t) => `${t}=${isHexColour(t)}`).join(" "));
console.log(["Hello, World!", "  Caldril -- the VM  ", "TypeScript 5.9 & Caldril 3"].map(slug).join(" | "));
