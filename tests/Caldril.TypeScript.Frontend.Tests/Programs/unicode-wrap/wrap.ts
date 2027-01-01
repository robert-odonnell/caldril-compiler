import { clusters, isWide, textWidth } from "./width.ts";

export interface WrapOptions {
  readonly width: number;
  readonly indent: string;
  readonly hangingIndent: string;
  readonly breakLongWords: boolean;
}

interface Piece {
  readonly text: string;
  readonly width: number;
  // Whether a space separated this piece from the one before it.
  readonly spaceBefore: boolean;
}

const NO_BREAK_BEFORE = "。、，）」！？";
const NO_BREAK_AFTER = "（「";

// Splits a paragraph into unbreakable pieces. Words split at spaces; a run of wide
// characters may break between any two of them, except around the punctuation above.
function pieces(paragraph: string): Piece[] {
  const out: Piece[] = [];
  for (const word of paragraph.split(" ")) {
    if (word === "") {
      continue;
    }
    let current = "";
    let first = true;
    let previous = "";
    for (const cluster of clusters(word)) {
      const base = Array.from(cluster)[0];
      const boundary =
        current !== "" &&
        (isWide(base) || isWide(previous)) &&
        !NO_BREAK_BEFORE.includes(base) &&
        !NO_BREAK_AFTER.includes(previous);
      if (boundary) {
        out.push({ text: current, width: textWidth(current), spaceBefore: first });
        first = false;
        current = "";
      }
      current += cluster;
      previous = base;
    }
    out.push({ text: current, width: textWidth(current), spaceBefore: first });
  }
  return out;
}

function splitLong(piece: Piece, room: number): string[] {
  const parts: string[] = [];
  let current = "";
  let used = 0;
  for (const cluster of clusters(piece.text)) {
    const w = textWidth(cluster);
    if (used + w > room && current !== "") {
      parts.push(current);
      current = "";
      used = 0;
    }
    current += cluster;
    used += w;
  }
  if (current !== "") {
    parts.push(current);
  }
  return parts;
}

export function wrapParagraph(paragraph: string, options: WrapOptions): string[] {
  const lines: string[] = [];
  let line = options.indent;
  let lineWidth = textWidth(options.indent);
  let empty = true;

  const flush = (): void => {
    lines.push(line);
    line = options.hangingIndent;
    lineWidth = textWidth(options.hangingIndent);
    empty = true;
  };

  for (const piece of pieces(paragraph)) {
    const gap = !empty && piece.spaceBefore ? 1 : 0;
    if (lineWidth + gap + piece.width <= options.width) {
      line += (gap === 1 ? " " : "") + piece.text;
      lineWidth += gap + piece.width;
      empty = false;
      continue;
    }
    if (!empty) {
      flush();
    }
    const room = options.width - lineWidth;
    if (piece.width <= room || !options.breakLongWords) {
      line += piece.text;
      lineWidth += piece.width;
      empty = false;
      continue;
    }
    const parts = splitLong(piece, room);
    parts.forEach((part, index) => {
      line += part;
      lineWidth += textWidth(part);
      empty = false;
      if (index < parts.length - 1) {
        flush();
      }
    });
  }
  if (!empty || lines.length === 0) {
    lines.push(line);
  }
  return lines;
}

export function wrapText(text: string, options: WrapOptions): string[] {
  const out: string[] = [];
  for (const paragraph of text.split("\n")) {
    if (paragraph.trim() === "") {
      out.push("");
    } else {
      out.push(...wrapParagraph(paragraph, options));
    }
  }
  return out;
}

export function justify(line: string, width: number): string {
  const words = line.trim().split(" ").filter((word) => word !== "");
  if (words.length < 2) {
    return line;
  }
  const total = words.reduce((sum, word) => sum + textWidth(word), 0);
  const gaps = words.length - 1;
  const spaces = width - total;
  if (spaces < gaps) {
    return line;
  }
  const each = Math.floor(spaces / gaps);
  let extra = spaces - each * gaps;
  let out = "";
  words.forEach((word, index) => {
    out += word;
    if (index < gaps) {
      out += " ".repeat(each + (extra > 0 ? 1 : 0));
      if (extra > 0) {
        extra--;
      }
    }
  });
  return out;
}
