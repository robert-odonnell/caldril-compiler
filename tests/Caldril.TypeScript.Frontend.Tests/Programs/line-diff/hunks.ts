import type { Edit } from "./diff.ts";

export interface Hunk {
  readonly oldStart: number;
  readonly oldCount: number;
  readonly newStart: number;
  readonly newCount: number;
  readonly edits: readonly Edit[];
}

function range(start: number, count: number): string {
  if (count === 1) {
    return String(start);
  }
  return String(count === 0 ? start - 1 : start) + "," + String(count);
}

// Groups the changes into hunks with `context` unchanged lines around each, merging
// hunks whose context would touch.
export function toHunks(edits: readonly Edit[], context: number): Hunk[] {
  const changed: number[] = [];
  edits.forEach((edit, index) => {
    if (edit.kind !== "keep") {
      changed.push(index);
    }
  });
  if (changed.length === 0) {
    return [];
  }

  const spans: { from: number; to: number }[] = [];
  for (const index of changed) {
    const from = Math.max(0, index - context);
    const to = Math.min(edits.length - 1, index + context);
    const last = spans.length > 0 ? spans[spans.length - 1] : undefined;
    if (last !== undefined && from <= last.to + 1) {
      last.to = to;
    } else {
      spans.push({ from, to });
    }
  }

  let oldLine = 1;
  let newLine = 1;
  let cursor = 0;
  const hunks: Hunk[] = [];
  for (const span of spans) {
    while (cursor < span.from) {
      const edit = edits[cursor++];
      if (edit.kind !== "insert") {
        oldLine++;
      }
      if (edit.kind !== "delete") {
        newLine++;
      }
    }
    const oldStart = oldLine;
    const newStart = newLine;
    const slice = edits.slice(span.from, span.to + 1);
    for (const edit of slice) {
      if (edit.kind !== "insert") {
        oldLine++;
      }
      if (edit.kind !== "delete") {
        newLine++;
      }
    }
    cursor = span.to + 1;
    hunks.push({
      oldStart,
      oldCount: oldLine - oldStart,
      newStart,
      newCount: newLine - newStart,
      edits: slice,
    });
  }
  return hunks;
}

export function formatUnified(oldName: string, newName: string, hunks: readonly Hunk[]): string[] {
  const lines: string[] = [];
  if (hunks.length === 0) {
    return lines;
  }
  lines.push("--- " + oldName);
  lines.push("+++ " + newName);
  for (const hunk of hunks) {
    lines.push(
      "@@ -" + range(hunk.oldStart, hunk.oldCount) + " +" + range(hunk.newStart, hunk.newCount) + " @@",
    );
    for (const edit of hunk.edits) {
      const marker = edit.kind === "keep" ? " " : edit.kind === "insert" ? "+" : "-";
      lines.push(marker + edit.text);
    }
  }
  return lines;
}

export function sideBySide(edits: readonly Edit[], width: number): string[] {
  const fit = (text: string): string => (text.length > width ? text.slice(0, width - 1) + "~" : text.padEnd(width));
  const number = (n: number): string => (n === 0 ? "  " : String(n).padStart(2));
  return edits.map((edit) => {
    const left = edit.kind === "insert" ? "" : edit.text;
    const right = edit.kind === "delete" ? "" : edit.text;
    const gutter = edit.kind === "keep" ? " | " : edit.kind === "insert" ? " > " : " < ";
    return (number(edit.oldLine) + " " + fit(left) + gutter + number(edit.newLine) + " " + right).trimEnd();
  });
}
