// Display widths for terminal text: combining marks take no column, East Asian wide
// and fullwidth characters take two, everything else takes one. The tables cover the
// Basic Multilingual Plane ranges this program meets.

interface Range {
  readonly from: number;
  readonly to: number;
}

const COMBINING: readonly Range[] = [
  { from: 0x0300, to: 0x036f },
  { from: 0x0483, to: 0x0489 },
  { from: 0x0591, to: 0x05bd },
  { from: 0x1ab0, to: 0x1aff },
  { from: 0x1dc0, to: 0x1dff },
  { from: 0x200b, to: 0x200d },
  { from: 0x20d0, to: 0x20ff },
  { from: 0xfe20, to: 0xfe2f },
];

const WIDE: readonly Range[] = [
  { from: 0x1100, to: 0x115f },
  { from: 0x2e80, to: 0x303e },
  { from: 0x3041, to: 0x33ff },
  { from: 0x3400, to: 0x4dbf },
  { from: 0x4e00, to: 0x9fff },
  { from: 0xac00, to: 0xd7a3 },
  { from: 0xf900, to: 0xfaff },
  { from: 0xfe30, to: 0xfe4f },
  { from: 0xff00, to: 0xff60 },
  { from: 0xffe0, to: 0xffe6 },
];

function inRanges(code: number, ranges: readonly Range[]): boolean {
  let low = 0;
  let high = ranges.length - 1;
  while (low <= high) {
    const middle = (low + high) >> 1;
    const range = ranges[middle];
    if (code < range.from) {
      high = middle - 1;
    } else if (code > range.to) {
      low = middle + 1;
    } else {
      return true;
    }
  }
  return false;
}

export function isCombining(ch: string): boolean {
  return inRanges(ch.codePointAt(0) ?? 0, COMBINING);
}

export function isWide(ch: string): boolean {
  return inRanges(ch.codePointAt(0) ?? 0, WIDE);
}

export function charWidth(ch: string): number {
  const code = ch.codePointAt(0) ?? 0;
  if (code < 0x20 || (code >= 0x7f && code < 0xa0)) {
    return 0;
  }
  if (inRanges(code, COMBINING)) {
    return 0;
  }
  return inRanges(code, WIDE) ? 2 : 1;
}

export function textWidth(text: string): number {
  let width = 0;
  for (const ch of text) {
    width += charWidth(ch);
  }
  return width;
}

// A cluster is a base character with the combining marks that follow it; a line is
// never broken inside one.
export function clusters(text: string): string[] {
  const out: string[] = [];
  for (const ch of text) {
    if (out.length > 0 && isCombining(ch)) {
      out[out.length - 1] += ch;
    } else {
      out.push(ch);
    }
  }
  return out;
}

export function padTo(text: string, width: number): string {
  const missing = width - textWidth(text);
  return missing > 0 ? text + " ".repeat(missing) : text;
}

export function truncate(text: string, width: number, ellipsis: string): string {
  if (textWidth(text) <= width) {
    return text;
  }
  const room = width - textWidth(ellipsis);
  let out = "";
  let used = 0;
  for (const cluster of clusters(text)) {
    const w = textWidth(cluster);
    if (used + w > room) {
      break;
    }
    out += cluster;
    used += w;
  }
  return out + ellipsis;
}
