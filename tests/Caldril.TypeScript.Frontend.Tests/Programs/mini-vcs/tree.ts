import { VcsError } from "./errors.ts";
import type { ObjectStore, TreeEntry } from "./objects.ts";

export function splitPath(path: string): string[] {
  const parts = path.split("/");
  for (const part of parts) {
    if (part === "" || part === "." || part === "..") {
      throw new VcsError(`invalid path "${path}"`);
    }
  }
  return parts;
}

type PathFile = [string[], string];

// Writes the tree of one directory: files whose path ends at this depth become file entries,
// the others are grouped by their next segment and written first as subtrees.
function writeLevel(store: ObjectStore, files: ReadonlyArray<PathFile>, depth: number): string {
  const entries: TreeEntry[] = [];
  const groups = new Map<string, PathFile[]>();
  for (const file of files) {
    const name = file[0].at(depth);
    if (name === undefined) throw new VcsError("Missing path component");
    if (depth === file[0].length - 1) {
      entries.push({ name, mode: "file", id: file[1] });
    } else {
      const group = groups.get(name);
      if (group === undefined) {
        groups.set(name, [file]);
      } else {
        group.push(file);
      }
    }
  }
  for (const [name, group] of groups) {
    entries.push({ name, mode: "dir", id: writeLevel(store, group, depth + 1) });
  }
  entries.sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
  return store.put({ kind: "tree", entries });
}

// Builds nested trees from a flat map of path to blob id and returns the root tree's id.
export function buildTree(store: ObjectStore, files: ReadonlyMap<string, string>): string {
  const split: PathFile[] = [];
  for (const [path, blobId] of files) {
    split.push([splitPath(path), blobId]);
  }
  return writeLevel(store, split, 0);
}

export function writeSnapshot(store: ObjectStore, contents: ReadonlyMap<string, string>): string {
  const blobs = new Map<string, string>();
  for (const [path, content] of contents) {
    blobs.set(path, store.put({ kind: "blob", content }));
  }
  return buildTree(store, blobs);
}

// The tree as a flat map of path to blob id, in path order within each directory.
export function flattenTree(store: ObjectStore, treeId: string): Map<string, string> {
  const flat = new Map<string, string>();
  const walk = (id: string, prefix: string): void => {
    for (const entry of store.tree(id).entries) {
      if (entry.mode === "dir") {
        walk(entry.id, prefix + entry.name + "/");
      } else {
        flat.set(prefix + entry.name, entry.id);
      }
    }
  };
  walk(treeId, "");
  return flat;
}

export function readSnapshot(store: ObjectStore, treeId: string): Map<string, string> {
  const contents = new Map<string, string>();
  for (const [path, blobId] of flattenTree(store, treeId)) {
    contents.set(path, store.blob(blobId).content);
  }
  return contents;
}

export type Change =
  | { readonly kind: "added"; readonly path: string; readonly id: string }
  | { readonly kind: "removed"; readonly path: string; readonly id: string }
  | { readonly kind: "modified"; readonly path: string; readonly before: string; readonly after: string };

export interface TreeDiff {
  readonly changes: ReadonlyArray<Change>;
  readonly prunedSubtrees: number;
}

// Compares two trees directory by directory. A subtree with the same id on both sides is
// not opened: equal ids mean equal content.
export function diffTrees(store: ObjectStore, beforeId: string, afterId: string): TreeDiff {
  const changes: Change[] = [];
  let pruned = 0;

  const emitAll = (entry: TreeEntry, path: string, kind: "added" | "removed"): void => {
    if (entry.mode === "file") {
      changes.push(kind === "added" ? { kind: "added", path, id: entry.id } : { kind: "removed", path, id: entry.id });
      return;
    }
    for (const child of store.tree(entry.id).entries) {
      emitAll(child, path + "/" + child.name, kind);
    }
  };

  const walk = (before: string, after: string, prefix: string): void => {
    const left = store.tree(before).entries;
    const right = store.tree(after).entries;
    let i = 0;
    let j = 0;
    while (i < left.length || j < right.length) {
      const a = i < left.length ? left[i] : undefined;
      const b = j < right.length ? right[j] : undefined;
      if (a !== undefined && (b === undefined || a.name < b.name)) {
        emitAll(a, prefix + a.name, "removed");
        i += 1;
      } else if (b !== undefined && (a === undefined || b.name < a.name)) {
        emitAll(b, prefix + b.name, "added");
        j += 1;
      } else if (a !== undefined && b !== undefined) {
        const path = prefix + a.name;
        if (a.mode !== b.mode) {
          emitAll(a, path, "removed");
          emitAll(b, path, "added");
        } else if (a.id === b.id) {
          pruned += a.mode === "dir" ? 1 : 0;
        } else if (a.mode === "dir") {
          walk(a.id, b.id, path + "/");
        } else {
          changes.push({ kind: "modified", path, before: a.id, after: b.id });
        }
        i += 1;
        j += 1;
      }
    }
  };

  if (beforeId !== afterId) {
    walk(beforeId, afterId, "");
  }
  return { changes, prunedSubtrees: pruned };
}

const CHANGE_LETTERS: Record<Change["kind"], string> = { added: "A", removed: "D", modified: "M" };

export function describeChange(change: Change): string {
  return `${CHANGE_LETTERS[change.kind]} ${change.path}`;
}
