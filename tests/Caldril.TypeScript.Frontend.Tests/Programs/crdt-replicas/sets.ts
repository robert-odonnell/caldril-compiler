// An observed-remove set, and a map of mergeable values whose keys form such a set.
import type { Crdt } from "./crdt.ts";

// Every addition carries a unique tag. A removal cancels the tags it has seen, so an
// addition made concurrently elsewhere, under a tag the remover never saw, survives.
export class OrSet implements Crdt<OrSet> {
  private readonly added: ReadonlyMap<string, ReadonlySet<string>>;
  private readonly removed: ReadonlySet<string>;

  constructor(added: ReadonlyMap<string, ReadonlySet<string>> = new Map(), removed: ReadonlySet<string> = new Set()) {
    this.added = added;
    this.removed = removed;
  }

  private tagsOf(element: string): ReadonlySet<string> {
    return this.added.get(element) ?? new Set<string>();
  }

  add(element: string, tag: string): OrSet {
    const next = new Map(this.added);
    next.set(element, new Set([...this.tagsOf(element), tag]));
    return new OrSet(next, this.removed);
  }

  remove(element: string): OrSet {
    return new OrSet(this.added, new Set([...this.removed, ...this.tagsOf(element)]));
  }

  has(element: string): boolean {
    for (const tag of this.tagsOf(element)) {
      if (!this.removed.has(tag)) {
        return true;
      }
    }
    return false;
  }

  values(): string[] {
    return Array.from(this.added.keys()).filter((element) => this.has(element)).sort();
  }

  merge(other: OrSet): OrSet {
    const next = new Map(this.added);
    for (const [element, tags] of other.added) {
      next.set(element, new Set([...this.tagsOf(element), ...tags]));
    }
    return new OrSet(next, new Set([...this.removed, ...other.removed]));
  }

  // The whole state in a fixed order: elements, their tags, and which tags are cancelled.
  private canonical(): string {
    const parts: string[] = [];
    for (const element of Array.from(this.added.keys()).sort()) {
      const tags = Array.from(this.tagsOf(element)).sort();
      parts.push(`${element}:${tags.map((tag) => (this.removed.has(tag) ? `-${tag}` : tag)).join(",")}`);
    }
    return parts.join(" ");
  }

  equals(other: OrSet): boolean {
    return this.canonical() === other.canonical();
  }

  describe(): string {
    return `{${this.values().join(", ")}}`;
  }
}

// A map from names to mergeable values. Its keys are an observed-remove set; every update
// re-adds its key, so an update concurrent with a removal brings the key back, and the
// value it then shows is the merge of everything written to that key.
export class CrdtMap<V extends Crdt<V>> implements Crdt<CrdtMap<V>> {
  private readonly present: OrSet;
  private readonly entries: ReadonlyMap<string, V>;

  constructor(present: OrSet = new OrSet(), entries: ReadonlyMap<string, V> = new Map()) {
    this.present = present;
    this.entries = entries;
  }

  update(key: string, tag: string, initial: V, change: (current: V) => V): CrdtMap<V> {
    const next = new Map(this.entries);
    next.set(key, change(this.entries.get(key) ?? initial));
    return new CrdtMap(this.present.add(key, tag), next);
  }

  remove(key: string): CrdtMap<V> {
    return new CrdtMap(this.present.remove(key), this.entries);
  }

  get(key: string): V | undefined {
    return this.present.has(key) ? this.entries.get(key) : undefined;
  }

  keys(): string[] {
    return this.present.values();
  }

  merge(other: CrdtMap<V>): CrdtMap<V> {
    const next = new Map(this.entries);
    for (const [key, theirs] of other.entries) {
      const mine = this.entries.get(key);
      next.set(key, mine === undefined ? theirs : mine.merge(theirs));
    }
    return new CrdtMap(this.present.merge(other.present), next);
  }

  equals(other: CrdtMap<V>): boolean {
    if (!this.present.equals(other.present) || this.entries.size !== other.entries.size) {
      return false;
    }
    for (const [key, mine] of this.entries) {
      const theirs = other.entries.get(key);
      if (theirs === undefined || !mine.equals(theirs)) {
        return false;
      }
    }
    return true;
  }

  describe(): string {
    return `{${this.keys().map((key) => `${key}=${this.entries.get(key)?.describe() ?? "?"}`).join(", ")}}`;
  }
}
