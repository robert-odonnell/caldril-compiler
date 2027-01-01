import { VcsError } from "./errors.ts";

export interface Blob {
  readonly kind: "blob";
  readonly content: string;
}

export interface TreeEntry {
  readonly name: string;
  readonly mode: "file" | "dir";
  readonly id: string;
}

export interface Tree {
  readonly kind: "tree";
  readonly entries: ReadonlyArray<TreeEntry>;
}

export interface Commit {
  readonly kind: "commit";
  readonly tree: string;
  readonly parents: ReadonlyArray<string>;
  readonly author: string;
  readonly time: number;
  readonly message: string;
}

export type VcsObject = Blob | Tree | Commit;

export const FNV_BASIS = 0x811c9dc5;
const SECOND_BASIS = 0x9747b28c;

function mix(hash: number, byte: number): number {
  return Math.imul(hash ^ byte, 16777619) >>> 0;
}

// FNV-1a over each code point's bytes, low byte first: the standard hash for ASCII text.
export function fnv1a(text: string, basis: number): number {
  let hash = basis >>> 0;
  for (const ch of text) {
    let rest = ch.codePointAt(0) ?? 0;
    do {
      hash = mix(hash, rest & 0xff);
      rest = rest >>> 8;
    } while (rest !== 0);
  }
  return hash;
}

export function hex8(value: number): string {
  return (value >>> 0).toString(16).padStart(8, "0");
}

export function objectId(serialized: string): string {
  return hex8(fnv1a(serialized, FNV_BASIS)) + hex8(fnv1a(serialized, SECOND_BASIS));
}

export function serialize(object: VcsObject): string {
  switch (object.kind) {
    case "blob":
      return "blob\n" + object.content;
    case "tree":
      return "tree\n" + object.entries.map((e) => `${e.mode} ${e.id} ${e.name}`).join("\n");
    case "commit": {
      const lines = [`tree ${object.tree}`];
      for (const parent of object.parents) {
        lines.push(`parent ${parent}`);
      }
      lines.push(`author ${object.author}`);
      lines.push(`time ${object.time}`);
      return "commit\n" + lines.join("\n") + "\n\n" + object.message;
    }
    default: {
      const unreachable: never = object;
      return unreachable;
    }
  }
}

// Objects are kept under the hash of their serialized form, so equal content is stored once.
export class ObjectStore {
  private readonly objects = new Map<string, VcsObject>();

  get size(): number {
    return this.objects.size;
  }

  put(object: VcsObject): string {
    const id = objectId(serialize(object));
    if (!this.objects.has(id)) {
      this.objects.set(id, object);
    }
    return id;
  }

  get(id: string): VcsObject {
    const object = this.objects.get(id);
    if (object === undefined) {
      throw new VcsError(`object ${id} is not in the store`);
    }
    return object;
  }

  blob(id: string): Blob {
    const object = this.get(id);
    if (object.kind !== "blob") {
      throw new VcsError(`object ${id} is a ${object.kind}, not a blob`);
    }
    return object;
  }

  tree(id: string): Tree {
    const object = this.get(id);
    if (object.kind !== "tree") {
      throw new VcsError(`object ${id} is a ${object.kind}, not a tree`);
    }
    return object;
  }

  commit(id: string): Commit {
    const object = this.get(id);
    if (object.kind !== "commit") {
      throw new VcsError(`object ${id} is a ${object.kind}, not a commit`);
    }
    return object;
  }

  commitsWithPrefix(prefix: string): string[] {
    const found: string[] = [];
    for (const [id, object] of this.objects) {
      if (object.kind === "commit" && id.startsWith(prefix)) {
        found.push(id);
      }
    }
    return found;
  }

  // Re-hashes every object: each must still serialize to the text its key was made from.
  verify(): number {
    let checked = 0;
    for (const [id, object] of this.objects) {
      if (objectId(serialize(object)) !== id) {
        throw new VcsError(`object ${id} does not match its id`);
      }
      checked += 1;
    }
    return checked;
  }
}
