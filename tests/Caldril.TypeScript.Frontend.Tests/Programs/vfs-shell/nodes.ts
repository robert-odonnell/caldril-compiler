export type Access = "read" | "write" | "search";

export abstract class FsNode {
  owner: string;
  group: string;
  mode: number;

  constructor(owner: string, group: string, mode: number) {
    this.owner = owner;
    this.group = group;
    this.mode = mode;
  }

  abstract readonly typeChar: string; // as `ls -l` shows it: "-", "d" or "l"

  // The file bytes held at or below this node: what the quota counts.
  abstract get stored(): number;

  // A deep copy that belongs to the copier.
  abstract clone(owner: string, group: string): FsNode;

  label(name: string): string {
    return name;
  }

  // The owner's bits apply to the owner, the group's to its other members, the last three to the rest.
  allows(user: string, group: string, access: Access): boolean {
    if (user === "root") return true;
    const shift = user === this.owner ? 6 : group === this.group ? 3 : 0;
    const bit = access === "read" ? 4 : access === "write" ? 2 : 1;
    return ((this.mode >> shift) & bit) !== 0;
  }

  get modeText(): string {
    const letters = "rwxrwxrwx";
    let text = "";
    for (let i = 0; i < 9; i++) {
      text += ((this.mode >> (8 - i)) & 1) !== 0 ? letters[i] : "-";
    }
    return text;
  }
}

export class FileNode extends FsNode {
  readonly typeChar = "-";
  content: string;

  constructor(owner: string, group: string, mode: number, content: string) {
    super(owner, group, mode);
    this.content = content;
  }

  replace(content: string): void {
    this.content = content;
  }

  override get stored(): number {
    return this.content.length;
  }

  override clone(owner: string, group: string): FsNode {
    return new FileNode(owner, group, this.mode, this.content);
  }
}

export class DirNode extends FsNode {
  readonly typeChar = "d";
  private readonly children = new Map<string, FsNode>();

  override get stored(): number {
    let total = 0;
    for (const child of this.children.values()) {
      total += child.stored;
    }
    return total;
  }

  override clone(owner: string, group: string): FsNode {
    const copy = new DirNode(owner, group, this.mode);
    for (const [name, child] of this.children) {
      copy.put(name, child.clone(owner, group));
    }
    return copy;
  }

  override label(name: string): string {
    return `${name}/`;
  }

  get(name: string): FsNode | undefined {
    return this.children.get(name);
  }

  put(name: string, node: FsNode): void {
    this.children.set(name, node);
  }

  remove(name: string): void {
    this.children.delete(name);
  }

  // The entries in name order.
  entries(): [string, FsNode][] {
    return [...this.children].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0));
  }
}

export class LinkNode extends FsNode {
  readonly typeChar = "l";
  readonly target: string;

  constructor(owner: string, group: string, target: string) {
    super(owner, group, 0o777);
    this.target = target;
  }

  override get stored(): number {
    return 0;
  }

  override clone(owner: string, group: string): FsNode {
    return new LinkNode(owner, group, this.target);
  }

  override label(name: string): string {
    return `${name} -> ${this.target}`;
  }
}
