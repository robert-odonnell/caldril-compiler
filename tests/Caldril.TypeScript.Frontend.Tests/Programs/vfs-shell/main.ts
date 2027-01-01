import { FsError, UsageError } from "./errors.ts";
import { DirNode, FileNode } from "./nodes.ts";
import type { FsNode } from "./nodes.ts";
import { Shell, tree } from "./shell.ts";
import { FileSystem } from "./vfs.ts";

const fs = new FileSystem(140);
const groups = new Map([["root", "root"], ["ann", "staff"], ["bob", "staff"], ["eve", "guest"]]);
const shell = new Shell(fs, groups);

// Counts the nodes of each kind, and adds up each owner's file bytes.
function census(node: FsNode, kinds: Map<string, number>, bytes: Map<string, number>): void {
  kinds.set(node.typeChar, (kinds.get(node.typeChar) ?? 0) + 1);
  if (node instanceof FileNode) bytes.set(node.owner, (bytes.get(node.owner) ?? 0) + node.content.length);
  if (node instanceof DirNode) {
    for (const entry of node.entries()) {
      census(entry[1], kinds, bytes);
    }
  }
}

const script = [
  "mkdir /home",
  "chmod 777 /home",
  "mkdir /srv/data",
  "mkdir -p /srv/data",
  "write /srv/data/motd welcome to the machine",
  "su ann",
  "mkdir -p /home/ann/docs/drafts",
  "cd /home/ann",
  "write notes.txt buy milk",
  "append notes.txt , eggs",
  "cat notes.txt",
  "write docs/plan.md # plan: ship it",
  "write docs/drafts/a.txt first draft",
  "cp docs/drafts/a.txt docs/drafts/b.txt",
  "append docs/drafts/b.txt (revised)",
  "ln -s docs/plan.md plan",
  "cat plan",
  "ls -l",
  "cat docs",
  "cat docs/missing.txt",
  "cat notes.txt/x",
  "mkdir docs",
  "rmdir docs",
  "cd docs/drafts/../../docs/./drafts",
  "cat ../../plan",
  "cd ../..",
  "ln -s loop-b loop-a",
  "ln -s loop-a loop-b",
  "cat loop-a",
  "chmod 640 notes.txt",
  "chmod 700 docs",
  "su bob",
  "cat notes.txt",
  "write intruder.txt hi",
  "chmod 644 notes.txt",
  "mkdir /home/bob",
  "cp -r /srv/data /home/bob/data",
  "mv /home/bob/data/motd /home/bob/motd.txt",
  "rm /home/bob/data",
  "rm -r /home/bob/data",
  "cp -r docs /home/bob/docs",
  "su eve",
  "cat notes.txt",
  "find /home -name *.txt",
  "su ann",
  "mv docs/drafts/b.txt docs/final.txt",
  "mv docs docs/drafts/inside",
  "cp -r docs backup",
  "rm -r docs/drafts",
  "cp -r docs backup",
  "ls -l backup",
  "du /home/ann",
  "find / -name f*",
];

let silent = 0;
let printed = 0;
const failures = new Map<string, number>();
let number = 0;
for (const line of script) {
  number++;
  const prompt = `${String(number).padStart(2, "0")} ${shell.user}$ ${line}`;
  try {
    const output = shell.run(line);
    if (output.length === 0) {
      silent++;
      continue;
    }
    printed++;
    if (output.length === 1) {
      console.log(`${prompt}  =>  ${output[0]}`);
    } else {
      console.log(prompt);
      for (const text of output) {
        console.log(`     ${text}`);
      }
    }
  } catch (error) {
    if (!(error instanceof FsError) && !(error instanceof UsageError)) throw new Error(`command ${number} crashed`);
    const code = error instanceof FsError ? error.code : "USAGE";
    failures.set(code, (failures.get(code) ?? 0) + 1);
    console.log(`${prompt}  !!  ${error.name} ${code}: ${error.message}`);
  }
}

console.log("-- the tree: name, owner, mode, bytes stored below");
const listing: string[] = [];
tree(fs.root, "", 0, listing);
for (const text of listing) {
  console.log(text);
}

const kinds = new Map<string, number>();
const bytes = new Map<string, number>();
census(fs.root, kinds, bytes);
const owners = [...bytes.keys()].sort();
const counted = owners.reduce((sum, owner) => sum + (bytes.get(owner) ?? 0), 0);
const failed = [...failures.keys()].sort().map((code) => `${code} ${failures.get(code) ?? 0}`);
console.log(`${script.length} commands: ${silent} silent, ${printed} with output, ${script.length - silent - printed} refused`);
console.log(`refused: ${failed.join(", ")}`);
console.log(`nodes: ${kinds.get("d") ?? 0} directories, ${kinds.get("-") ?? 0} files, ${kinds.get("l") ?? 0} links`);
console.log(
  `bytes: ${owners.map((owner) => `${owner} ${bytes.get(owner) ?? 0}`).join(" + ")} = ${counted}; ` +
    `counter ${fs.used}, root holds ${fs.root.stored}, free ${fs.quota - fs.used} of ${fs.quota}`,
);
