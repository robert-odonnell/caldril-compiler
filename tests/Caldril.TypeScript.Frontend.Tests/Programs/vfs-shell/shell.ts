import { UsageError } from "./errors.ts";
import { DirNode } from "./nodes.ts";
import type { FsNode } from "./nodes.ts";
import type { FileSystem, Session } from "./vfs.ts";

type Handler = (flags: ReadonlySet<string>, operands: readonly string[]) => string[];

interface Command {
  readonly operands: number; // the fewest operands it takes
  readonly run: Handler;
}

function longLine(name: string, node: FsNode): string {
  const size = String(node.stored).padStart(3);
  return `${node.typeChar}${node.modeText} ${node.owner.padEnd(4)} ${node.group.padEnd(5)} ${size} ${node.label(name)}`;
}

// The subtree as indented lines: name, owner, mode in octal, bytes stored below.
export function tree(node: FsNode, name: string, depth: number, out: string[]): void {
  const label = `${"  ".repeat(depth)}${node.label(name)}`;
  out.push(`${label.padEnd(30)} ${node.owner.padEnd(4)} ${node.mode.toString(8)} ${String(node.stored).padStart(3)}`);
  if (node instanceof DirNode) {
    for (const [childName, child] of node.entries()) {
      tree(child, childName, depth + 1, out);
    }
  }
}

export class Shell {
  private readonly groups: ReadonlyMap<string, string>;
  private readonly commands = new Map<string, Command>();
  private session: Session = { user: "root", group: "root", cwd: "/" };

  constructor(fs: FileSystem, groups: ReadonlyMap<string, string>) {
    this.groups = groups;
    const silent = (action: () => void): string[] => {
      action();
      return [];
    };
    this.define("mkdir", 1, (flags, [path]) => silent(() => fs.mkdir(this.session, path, flags.has("-p"))));
    this.define("write", 1, (_flags, [path, ...words]) => silent(() => fs.write(this.session, path, words.join(" "), false)));
    this.define("append", 1, (_flags, [path, ...words]) => silent(() => fs.write(this.session, path, words.join(" "), true)));
    this.define("cat", 1, (_flags, [path]) => [fs.read(this.session, path)]);
    this.define("ls", 0, (flags, operands) => {
      const entries = fs.list(this.session, operands.at(0) ?? ".");
      if (flags.has("-l")) return entries.map(([name, node]) => longLine(name, node));
      return [entries.map(([name, node]) => node.label(name)).join("  ")];
    });
    this.define("mv", 2, (_flags, [from, to]) => silent(() => fs.move(this.session, from, to)));
    this.define("cp", 2, (flags, [from, to]) => silent(() => fs.copy(this.session, from, to, flags.has("-r"))));
    this.define("rm", 1, (flags, [path]) => silent(() => fs.remove(this.session, path, flags.has("-r"))));
    this.define("ln", 2, (flags, [target, path]) => {
      if (!flags.has("-s")) throw new UsageError("ln", "only symbolic links are made: ln -s target name");
      return silent(() => fs.link(this.session, target, path));
    });
    this.define("chmod", 2, (_flags, [mode, path]) => {
      const valid = mode.length === 3 && [...mode].every((digit) => digit >= "0" && digit <= "7");
      if (!valid) throw new UsageError("chmod", `not an octal mode: ${mode}`);
      return silent(() => fs.chmod(this.session, parseInt(mode, 8), path));
    });
    this.define("du", 0, (_flags, operands) => {
      const found = fs.lookup(this.session, operands.at(0) ?? ".");
      return [`${found.node.stored} ${found.path}`];
    });
    this.define("find", 2, (flags, [path, pattern]) => {
      if (!flags.has("-name")) throw new UsageError("find", "the pattern follows -name");
      return fs.find(this.session, path, pattern);
    });
    this.define("cd", 1, (_flags, [path]) => {
      this.session = { ...this.session, cwd: fs.directory(this.session, path).path };
      return [this.session.cwd];
    });
    this.define("su", 1, (_flags, [user]) => {
      const group = this.groups.get(user);
      if (group === undefined) throw new UsageError("su", `no such user: ${user}`);
      this.session = { ...this.session, user, group };
      return [];
    });
  }

  get user(): string {
    return this.session.user;
  }

  // Runs one line and gives its output lines. Words that start with "-" are flags.
  run(line: string): string[] {
    const words = line.split(" ").filter((word) => word !== "");
    const name = words.at(0) ?? "";
    const command = this.commands.get(name);
    if (command === undefined) throw new UsageError(name, "unknown command");
    const flags = new Set(words.slice(1).filter((word) => word.startsWith("-")));
    const operands = words.slice(1).filter((word) => !word.startsWith("-"));
    if (operands.length < command.operands) {
      throw new UsageError(name, `takes ${command.operands} operands, not ${operands.length}`);
    }
    return command.run(flags, operands);
  }

  private define(name: string, operands: number, run: Handler): void {
    this.commands.set(name, { operands, run });
  }
}
