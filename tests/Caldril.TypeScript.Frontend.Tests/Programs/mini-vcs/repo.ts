import { MergeConflictError, UnknownRefError, VcsError } from "./errors.ts";
import type { Conflict } from "./errors.ts";
import { ObjectStore } from "./objects.ts";
import type { Commit } from "./objects.ts";
import { buildTree, flattenTree, readSnapshot, splitPath, writeSnapshot } from "./tree.ts";

export type Head =
  | { readonly kind: "branch"; readonly name: string }
  | { readonly kind: "detached"; readonly commit: string };

export type MergeResult =
  | { readonly kind: "up-to-date" }
  | { readonly kind: "fast-forward"; readonly from: string; readonly to: string }
  | { readonly kind: "merged"; readonly commit: string; readonly base: string; readonly taken: string[] };

export class Repository {
  readonly store = new ObjectStore();
  private readonly branches = new Map<string, string>();
  private readonly author: string;
  private head: Head = { kind: "branch", name: "main" };
  private workdir = new Map<string, string>();
  private clock = 0;

  constructor(author: string) {
    this.author = author;
  }

  get headName(): string {
    return this.head.kind === "branch" ? this.head.name : `detached at ${this.head.commit.slice(0, 8)}`;
  }

  headCommit(): string | undefined {
    return this.head.kind === "branch" ? this.branches.get(this.head.name) : this.head.commit;
  }

  write(path: string, content: string): void {
    splitPath(path);
    this.workdir.set(path, content);
  }

  read(path: string): string | undefined {
    return this.workdir.get(path);
  }

  remove(path: string): boolean {
    return this.workdir.delete(path);
  }

  files(): string[] {
    return [...this.workdir.keys()].sort();
  }

  commit(message: string): string {
    const parent = this.headCommit();
    const tree = writeSnapshot(this.store, this.workdir);
    if (parent !== undefined && this.store.commit(parent).tree === tree) {
      throw new VcsError("nothing to commit");
    }
    return this.record(tree, parent === undefined ? [] : [parent], message);
  }

  private record(tree: string, parents: ReadonlyArray<string>, message: string): string {
    this.clock += 1;
    const id = this.store.put({ kind: "commit", tree, parents, author: this.author, time: this.clock, message });
    this.moveHead(id);
    return id;
  }

  private moveHead(id: string): void {
    if (this.head.kind === "branch") {
      this.branches.set(this.head.name, id);
    } else {
      this.head = { kind: "detached", commit: id };
    }
  }

  createBranch(name: string, ref: string): string {
    if (this.branches.has(name)) {
      throw new VcsError(`branch "${name}" already exists`);
    }
    const id = this.resolve(ref);
    this.branches.set(name, id);
    return id;
  }

  // A ref is HEAD, a branch name, or a unique prefix (four characters or more) of a commit id.
  resolve(ref: string): string {
    if (ref === "HEAD") {
      const head = this.headCommit();
      if (head === undefined) {
        throw new UnknownRefError(ref, "there are no commits yet");
      }
      return head;
    }
    const branch = this.branches.get(ref);
    if (branch !== undefined) {
      return branch;
    }
    const matches = ref.length >= 4 ? this.store.commitsWithPrefix(ref) : [];
    if (matches.length !== 1) {
      throw new UnknownRefError(ref, matches.length > 1 ? "ambiguous commit prefix" : "no such branch or commit");
    }
    return matches[0];
  }

  checkout(ref: string): void {
    const id = this.resolve(ref);
    this.head = this.branches.has(ref) ? { kind: "branch", name: ref } : { kind: "detached", commit: id };
    this.workdir = readSnapshot(this.store, this.store.commit(id).tree);
  }

  ancestors(start: string): Set<string> {
    const seen = new Set<string>([start]);
    const queue = [start];
    for (let next = 0; next < queue.length; next++) {
      for (const parent of this.store.commit(queue[next]).parents) {
        if (!seen.has(parent)) {
          seen.add(parent);
          queue.push(parent);
        }
      }
    }
    return seen;
  }

  // Every ancestor of the ref, newest first. Commit times are unique, so the order is total.
  log(ref: string): Array<[string, Commit]> {
    const entries: Array<[string, Commit]> = [];
    for (const id of this.ancestors(this.resolve(ref))) {
      entries.push([id, this.store.commit(id)]);
    }
    return entries.sort((a, b) => b[1].time - a[1].time);
  }

  // The newest common ancestor: no other common ancestor can descend from it.
  mergeBase(a: string, b: string): string | undefined {
    const mine = this.ancestors(a);
    let best: string | undefined = undefined;
    let bestTime = -1;
    for (const id of this.ancestors(b)) {
      const time = this.store.commit(id).time;
      if (mine.has(id) && time > bestTime) {
        best = id;
        bestTime = time;
      }
    }
    return best;
  }

  merge(ref: string): MergeResult {
    const theirs = this.resolve(ref);
    const ours = this.resolve("HEAD");
    const base = this.mergeBase(ours, theirs);
    if (base === undefined) {
      throw new VcsError(`"${ref}" shares no history with ${this.headName}`);
    }
    if (base === theirs) {
      return { kind: "up-to-date" };
    }
    if (base === ours) {
      this.moveHead(theirs);
      this.workdir = readSnapshot(this.store, this.store.commit(theirs).tree);
      return { kind: "fast-forward", from: ours, to: theirs };
    }
    const baseFiles = flattenTree(this.store, this.store.commit(base).tree);
    const ourFiles = flattenTree(this.store, this.store.commit(ours).tree);
    const theirFiles = flattenTree(this.store, this.store.commit(theirs).tree);
    const paths = [...new Set<string>([...baseFiles.keys(), ...ourFiles.keys(), ...theirFiles.keys()])].sort();
    const merged = new Map<string, string>();
    const conflicts: Conflict[] = [];
    const taken: string[] = [];
    for (const path of paths) {
      const b = baseFiles.get(path);
      const o = ourFiles.get(path);
      const t = theirFiles.get(path);
      let winner = o;
      if (o !== t && b === o) {
        winner = t;
        taken.push(path);
      } else if (o !== t && b !== t) {
        if (b === undefined) {
          conflicts.push({ path, reason: "both-added" });
        } else if (o === undefined) {
          conflicts.push({ path, reason: "delete-modify" });
        } else {
          conflicts.push({ path, reason: t === undefined ? "modify-delete" : "both-modified" });
        }
      }
      if (winner !== undefined) {
        merged.set(path, winner);
      }
    }
    if (conflicts.length > 0) {
      throw new MergeConflictError(ours, theirs, conflicts);
    }
    const tree = buildTree(this.store, merged);
    const commit = this.record(tree, [ours, theirs], `Merge ${ref} into ${this.headName}`);
    this.workdir = readSnapshot(this.store, tree);
    return { kind: "merged", commit, base, taken };
  }
}
