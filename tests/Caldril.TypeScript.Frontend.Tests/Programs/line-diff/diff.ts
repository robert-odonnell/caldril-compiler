export type EditKind = "keep" | "insert" | "delete";

export interface Edit {
  readonly kind: EditKind;
  readonly text: string;
  // One-based line numbers; 0 where the line does not exist on that side.
  readonly oldLine: number;
  readonly newLine: number;
}

export interface DiffStatistics {
  readonly kept: number;
  readonly inserted: number;
  readonly deleted: number;
  readonly similarity: number;
}

function lcsTable(a: readonly string[], b: readonly string[]): number[][] {
  const table: number[][] = [];
  for (let i = 0; i <= a.length; i++) {
    table.push(new Array<number>(b.length + 1).fill(0));
  }
  for (let i = a.length - 1; i >= 0; i--) {
    for (let j = b.length - 1; j >= 0; j--) {
      if (a[i] === b[j]) {
        table[i][j] = table[i + 1][j + 1] + 1;
      } else {
        table[i][j] = Math.max(table[i + 1][j], table[i][j + 1]);
      }
    }
  }
  return table;
}

export function diffLines(before: readonly string[], after: readonly string[]): Edit[] {
  // Trim the common prefix and suffix first: most edits touch a small part of a file.
  let prefix = 0;
  while (prefix < before.length && prefix < after.length && before[prefix] === after[prefix]) {
    prefix++;
  }
  let suffix = 0;
  while (
    suffix < before.length - prefix &&
    suffix < after.length - prefix &&
    before[before.length - 1 - suffix] === after[after.length - 1 - suffix]
  ) {
    suffix++;
  }
  const a = before.slice(prefix, before.length - suffix);
  const b = after.slice(prefix, after.length - suffix);
  const table = lcsTable(a, b);

  const edits: Edit[] = [];
  for (let k = 0; k < prefix; k++) {
    edits.push({ kind: "keep", text: before[k], oldLine: k + 1, newLine: k + 1 });
  }
  let i = 0;
  let j = 0;
  while (i < a.length || j < b.length) {
    if (i < a.length && j < b.length && a[i] === b[j]) {
      edits.push({ kind: "keep", text: a[i], oldLine: prefix + i + 1, newLine: prefix + j + 1 });
      i++;
      j++;
    } else if (i < a.length && (j === b.length || table[i + 1][j] >= table[i][j + 1])) {
      edits.push({ kind: "delete", text: a[i], oldLine: prefix + i + 1, newLine: 0 });
      i++;
    } else {
      edits.push({ kind: "insert", text: b[j], oldLine: 0, newLine: prefix + j + 1 });
      j++;
    }
  }
  for (let k = 0; k < suffix; k++) {
    const oldIndex = before.length - suffix + k;
    const newIndex = after.length - suffix + k;
    edits.push({ kind: "keep", text: before[oldIndex], oldLine: oldIndex + 1, newLine: newIndex + 1 });
  }
  return edits;
}

export function statistics(edits: readonly Edit[]): DiffStatistics {
  let kept = 0;
  let inserted = 0;
  let deleted = 0;
  for (const edit of edits) {
    if (edit.kind === "keep") {
      kept++;
    } else if (edit.kind === "insert") {
      inserted++;
    } else {
      deleted++;
    }
  }
  const total = 2 * kept + inserted + deleted;
  return { kept, inserted, deleted, similarity: total === 0 ? 1 : (2 * kept) / total };
}

export function applyEdits(before: readonly string[], edits: readonly Edit[]): string[] {
  const result: string[] = [];
  let cursor = 0;
  for (const edit of edits) {
    switch (edit.kind) {
      case "keep":
        if (before[cursor] !== edit.text) {
          throw new Error("patch does not apply at line " + String(cursor + 1));
        }
        result.push(edit.text);
        cursor++;
        break;
      case "delete":
        if (before[cursor] !== edit.text) {
          throw new Error("patch does not apply at line " + String(cursor + 1));
        }
        cursor++;
        break;
      case "insert":
        result.push(edit.text);
        break;
    }
  }
  if (cursor !== before.length) {
    throw new Error("patch ends at line " + String(cursor) + " of " + String(before.length));
  }
  return result;
}

export function invert(edits: readonly Edit[]): Edit[] {
  return edits.map((edit): Edit => {
    if (edit.kind === "keep") {
      return { kind: "keep", text: edit.text, oldLine: edit.newLine, newLine: edit.oldLine };
    }
    return {
      kind: edit.kind === "insert" ? "delete" : "insert",
      text: edit.text,
      oldLine: edit.newLine,
      newLine: edit.oldLine,
    };
  });
}
