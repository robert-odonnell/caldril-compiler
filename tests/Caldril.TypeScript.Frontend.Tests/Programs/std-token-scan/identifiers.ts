import { Ascii } from "./ascii.ts";

const text = Ascii;

export type Style = "camelCase" | "PascalCase" | "snake_case" | "SCREAMING_SNAKE" | "lowercase" | "mixed";

function code(ch: string): number {
  return ch.codePointAt(0) ?? 0;
}

function isUpper(ch: string): boolean {
  return text.isAsciiUpper(code(ch));
}

function isLower(ch: string): boolean {
  return text.isAsciiLower(code(ch));
}

function isDigit(ch: string): boolean {
  return text.isAsciiDigit(code(ch));
}

export function style(identifier: string): Style {
  const letters = Array.from(identifier).filter((ch) => isUpper(ch) || isLower(ch));
  const hasUpper = letters.some(isUpper);
  const hasLower = letters.some(isLower);
  const hasUnderscore = identifier.includes("_");
  if (hasUnderscore) {
    if (!hasUpper) {
      return "snake_case";
    }
    return hasLower ? "mixed" : "SCREAMING_SNAKE";
  }
  if (!hasUpper) {
    return "lowercase";
  }
  if (!hasLower) {
    return "SCREAMING_SNAKE";
  }
  return isUpper(identifier[0]) ? "PascalCase" : "camelCase";
}

// Splits an identifier into its words: at underscores, at a lower-to-upper step,
// before the last capital of a run of capitals ("HTTPServer"), and around digits.
export function words(identifier: string): string[] {
  const out: string[] = [];
  let current = "";
  const chars = Array.from(identifier);
  const flush = (): void => {
    if (current !== "") {
      out.push(current.toLowerCase());
      current = "";
    }
  };
  for (let i = 0; i < chars.length; i++) {
    const ch = chars[i];
    if (ch === "_") {
      flush();
      continue;
    }
    if (current !== "") {
      const previous = chars[i - 1];
      const next = i + 1 < chars.length ? chars[i + 1] : "";
      const lowerToUpper = isLower(previous) && isUpper(ch);
      const acronymEnd = isUpper(previous) && isUpper(ch) && next !== "" && isLower(next);
      const digitEdge = isDigit(previous) !== isDigit(ch);
      if (lowerToUpper || acronymEnd || digitEdge) {
        flush();
      }
    }
    current += ch;
  }
  flush();
  return out;
}

function capitalize(word: string): string {
  return word === "" ? word : word[0].toUpperCase() + word.slice(1);
}

export function convert(identifier: string, to: Style): string {
  const parts = words(identifier);
  switch (to) {
    case "camelCase":
      return parts.map((word, index) => (index === 0 ? word : capitalize(word))).join("");
    case "PascalCase":
      return parts.map(capitalize).join("");
    case "snake_case":
      return parts.join("_");
    case "SCREAMING_SNAKE":
      return parts.join("_").toUpperCase();
    case "lowercase":
    case "mixed":
      return parts.join("");
  }
}
