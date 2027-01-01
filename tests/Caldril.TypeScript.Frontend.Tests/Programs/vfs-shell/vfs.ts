import { ExistsError, FsError, IsADirectoryError, NotADirectoryError, NotFoundError } from "./errors.ts";
import { PermissionDeniedError, QuotaExceededError, TooManyLinksError } from "./errors.ts";
import { DirNode, FileNode, LinkNode } from "./nodes.ts";
import type { Access, FsNode } from "./nodes.ts";

export interface Session {
  readonly user: string;
  readonly group: string;
  readonly cwd: string;
}

// A node and its canonical path: absolute, with no ".", ".." or symbolic link in it.
export interface Located {
  readonly node: FsNode;
  readonly path: string;
}

// A directory and a name in it, with the entry of that name if there is one.
interface Slot {
  readonly dir: DirNode;
  readonly dirPath: string;
  readonly name: string;
  readonly path: string;
  readonly node: FsNode | undefined;
}

const MAX_LINKS = 8;

export function join(dirPath: string, name: string): string {
  return dirPath === "/" ? `/${name}` : `${dirPath}/${name}`;
}

export function baseName(path: string): string {
  return path.slice(path.lastIndexOf("/") + 1);
}

// A pattern with at most one "*", which stands for any run of characters.
export function matches(name: string, pattern: string): boolean {
  const star = pattern.indexOf("*");
  if (star < 0) return name === pattern;
  const head = pattern.slice(0, star);
  const tail = pattern.slice(star + 1);
  return name.length >= head.length + tail.length && name.startsWith(head) && name.endsWith(tail);
}

export class FileSystem {
  readonly root = new DirNode("root", "root", 0o755);
  readonly quota: number;
  private stored = 0;

  constructor(quota: number) {
    this.quota = quota;
  }

  get used(): number {
    return this.stored;
  }

  // Walks the path a component at a time: ".." is the directory above the one reached, and a
  // symbolic link is replaced by its target (the last component's only if `followLast`).
  lookup(session: Session, path: string, followLast: boolean = true): Located {
    const todo = (path.startsWith("/") ? path : `${session.cwd}/${path}`).split("/").reverse();
    const dirs: DirNode[] = [this.root];
    const names: string[] = [];
    let current: FsNode = this.root;
    let links = 0;
    while (todo.length > 0) {
      const part = todo.pop();
      if (part === undefined || part === "" || part === ".") continue;
      const here = `/${names.join("/")}`;
      if (!(current instanceof DirNode)) throw new NotADirectoryError(here);
      this.demand(session, current, "search", here);
      if (part === "..") {
        if (dirs.length > 1) {
          dirs.pop();
          names.pop();
        }
        current = dirs[dirs.length - 1];
        continue;
      }
      const child = current.get(part);
      if (child === undefined) throw new NotFoundError(join(here, part));
      if (child instanceof LinkNode && (followLast || todo.some((rest) => rest !== "" && rest !== "."))) {
        links++;
        if (links > MAX_LINKS) throw new TooManyLinksError(path, MAX_LINKS);
        if (child.target.startsWith("/")) {
          dirs.splice(1);
          names.splice(0);
          current = this.root;
        }
        todo.push(...child.target.split("/").reverse());
        continue;
      }
      names.push(part);
      if (child instanceof DirNode) dirs.push(child);
      current = child;
    }
    return { node: current, path: `/${names.join("/")}` };
  }

  directory(session: Session, path: string): { readonly node: DirNode; readonly path: string } {
    const found = this.lookup(session, path);
    if (!(found.node instanceof DirNode)) throw new NotADirectoryError(found.path);
    this.demand(session, found.node, "search", found.path);
    return { node: found.node, path: found.path };
  }

  // With `parents`, the missing directories above are made first, and an existing one is no error.
  mkdir(session: Session, path: string, parents: boolean): void {
    const cut = path.lastIndexOf("/");
    if (parents && cut > 0) this.mkdir(session, path.slice(0, cut), true);
    if (parents && this.slot(session, path).node !== undefined) {
      this.directory(session, path);
      return;
    }
    this.create(session, path, (owner, group) => new DirNode(owner, group, 0o755));
  }

  link(session: Session, target: string, path: string): void {
    this.create(session, path, (owner, group) => new LinkNode(owner, group, target));
  }

  write(session: Session, path: string, text: string, append: boolean): void {
    const slot = this.slot(session, path);
    if (slot.node === undefined) {
      this.demand(session, slot.dir, "write", slot.dirPath);
      this.charge(text.length, slot.path);
      slot.dir.put(slot.name, new FileNode(session.user, session.group, 0o644, text));
      return;
    }
    const found = this.lookup(session, path);
    if (!(found.node instanceof FileNode)) throw new IsADirectoryError(found.path);
    this.demand(session, found.node, "write", found.path);
    const content = append ? found.node.content + text : text;
    this.charge(content.length - found.node.content.length, found.path);
    found.node.replace(content);
  }

  read(session: Session, path: string): string {
    const found = this.lookup(session, path);
    if (!(found.node instanceof FileNode)) throw new IsADirectoryError(found.path);
    this.demand(session, found.node, "read", found.path);
    return found.node.content;
  }

  // A directory's entries in name order, or the one entry that a file is.
  list(session: Session, path: string): [string, FsNode][] {
    const found = this.lookup(session, path);
    if (!(found.node instanceof DirNode)) return [[baseName(found.path), found.node]];
    this.demand(session, found.node, "read", found.path);
    return found.node.entries();
  }

  remove(session: Session, path: string, recursive: boolean): void {
    const slot = this.slot(session, path);
    if (slot.node === undefined) throw new NotFoundError(slot.path);
    if (slot.node instanceof DirNode && !recursive) throw new IsADirectoryError(slot.path);
    this.demand(session, slot.dir, "write", slot.dirPath);
    this.stored -= slot.node.stored;
    slot.dir.remove(slot.name);
  }

  move(session: Session, from: string, to: string): void {
    const source = this.slot(session, from);
    if (source.node === undefined) throw new NotFoundError(source.path);
    const target = this.destination(session, to, source.name);
    if (`${target.path}/`.startsWith(`${source.path}/`)) {
      throw new FsError("EINVAL", source.path, `cannot move ${source.path} into itself`);
    }
    this.demand(session, source.dir, "write", source.dirPath);
    this.demand(session, target.dir, "write", target.dirPath);
    source.dir.remove(source.name);
    target.dir.put(target.name, source.node);
  }

  copy(session: Session, from: string, to: string, recursive: boolean): void {
    const source = this.lookup(session, from);
    if (source.node instanceof DirNode && !recursive) throw new IsADirectoryError(source.path);
    this.demandReadable(session, source.node, source.path);
    const target = this.destination(session, to, baseName(source.path));
    this.demand(session, target.dir, "write", target.dirPath);
    this.charge(source.node.stored, target.path);
    target.dir.put(target.name, source.node.clone(session.user, session.group));
  }

  chmod(session: Session, mode: number, path: string): void {
    const found = this.lookup(session, path);
    if (session.user !== "root" && session.user !== found.node.owner) {
      throw new PermissionDeniedError(found.path, session.user, "chmod");
    }
    found.node.mode = mode;
  }

  // The canonical paths at and below `path` whose names match; unreadable directories are skipped.
  find(session: Session, path: string, pattern: string): string[] {
    const start = this.lookup(session, path, false);
    const hits: string[] = [];
    this.collect(session, start.node, start.path, pattern, hits);
    return hits;
  }

  private collect(session: Session, node: FsNode, path: string, pattern: string, hits: string[]): void {
    if (matches(baseName(path), pattern)) hits.push(path);
    if (node instanceof DirNode && node.allows(session.user, session.group, "read")) {
      for (const [name, child] of node.entries()) {
        this.collect(session, child, join(path, name), pattern, hits);
      }
    }
  }

  // A copy reads every file and lists every directory of the subtree.
  private demandReadable(session: Session, node: FsNode, path: string): void {
    this.demand(session, node, "read", path);
    if (node instanceof DirNode) {
      for (const [name, child] of node.entries()) {
        this.demandReadable(session, child, join(path, name));
      }
    }
  }

  private demand(session: Session, node: FsNode, access: Access, path: string): void {
    if (!node.allows(session.user, session.group, access)) throw new PermissionDeniedError(path, session.user, access);
  }

  // Takes `bytes` from the free space (or gives them back, if negative).
  private charge(bytes: number, path: string): void {
    const free = this.quota - this.stored;
    if (bytes > free) throw new QuotaExceededError(path, bytes, free);
    this.stored += bytes;
  }

  // The directory that holds the path's last name, which is not followed if it is a link.
  private slot(session: Session, path: string): Slot {
    const cut = path.lastIndexOf("/");
    const name = path.slice(cut + 1);
    if (name === "" || name === "." || name === "..") throw new FsError("EINVAL", path, `not an entry name: ${path}`);
    const parent = this.directory(session, cut < 0 ? "." : cut === 0 ? "/" : path.slice(0, cut));
    return { dir: parent.node, dirPath: parent.path, name, path: join(parent.path, name), node: parent.node.get(name) };
  }

  private create(session: Session, path: string, make: (owner: string, group: string) => FsNode): void {
    const slot = this.slot(session, path);
    if (slot.node !== undefined) throw new ExistsError(slot.path);
    this.demand(session, slot.dir, "write", slot.dirPath);
    slot.dir.put(slot.name, make(session.user, session.group));
  }

  // Where a moved or copied node lands: in `to` if that is a directory, otherwise as `to` itself.
  private destination(session: Session, to: string, sourceName: string): Slot {
    const slot = this.slot(session, to);
    if (slot.node === undefined) return slot;
    if (!(slot.node instanceof DirNode)) throw new ExistsError(slot.path);
    this.demand(session, slot.node, "search", slot.path);
    const path = join(slot.path, sourceName);
    if (slot.node.get(sourceName) !== undefined) throw new ExistsError(path);
    return { dir: slot.node, dirPath: slot.path, name: sourceName, path, node: undefined };
  }
}
