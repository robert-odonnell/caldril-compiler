import { MergeConflictError, UnknownRefError, VcsError } from "./errors.ts";
import { FNV_BASIS, fnv1a, hex8 } from "./objects.ts";
import { Repository } from "./repo.ts";
import { describeChange, diffTrees } from "./tree.ts";

const repo = new Repository("ada");
const store = repo.store;
const names = new Map<string, string>();

function label(id: string): string {
  return names.get(id) ?? id.slice(0, 8);
}

function commit(message: string): string {
  const id = repo.commit(message);
  names.set(id, `c${names.size + 1}`);
  const parents = store.commit(id).parents.map(label).join(", ");
  console.log(`${label(id)} ${id.slice(0, 8)} on ${repo.headName}: "${message}" parents [${parents}]`);
  return id;
}

function showDiff(from: string, to: string): void {
  const diff = diffTrees(store, store.commit(from).tree, store.commit(to).tree);
  const text = diff.changes.map(describeChange).join(", ");
  console.log(`diff ${label(from)}..${label(to)}: ${text}; equal subtrees skipped: ${diff.prunedSubtrees}`);
}

function merge(ref: string): string {
  const result = repo.merge(ref);
  switch (result.kind) {
    case "up-to-date":
      return "already up to date";
    case "fast-forward":
      return `fast-forward ${label(result.from)} -> ${label(result.to)}`;
    case "merged":
      names.set(result.commit, `c${names.size + 1}`);
      return `${label(result.commit)} over base ${label(result.base)}, took ${result.taken.join(", ")}`;
    default: {
      const unreachable: never = result;
      return unreachable;
    }
  }
}

function checkout(ref: string): string {
  repo.checkout(ref);
  return `HEAD is ${repo.headName}`;
}

function attempt(what: string, action: () => string): void {
  try {
    console.log(`${what}: ${action()}`);
  } catch (error) {
    if (error instanceof MergeConflictError) {
      const sides = `ours ${label(error.ours)}, theirs ${label(error.theirs)}`;
      console.log(`${what}: ${error.name} (${sides}): ${error.message}`);
      console.log(`  ${error.conflicts.map((c) => `${c.path}: ${c.reason}`).join("; ")}`);
    } else if (error instanceof UnknownRefError) {
      console.log(`${what}: ${error.name} for "${error.ref}": ${error.reason}`);
    } else if (error instanceof VcsError) {
      console.log(`${what}: ${error.name}: ${error.message}`);
    } else {
      throw error;
    }
  }
}

const known = ["", "a", "foobar"].map((text) => `"${text}" ${hex8(fnv1a(text, FNV_BASIS))}`);
console.log(`fnv1a: ${known.join(", ")}`);
attempt("checkout HEAD in an empty repository", () => checkout("HEAD"));

const initial = new Map<string, string>([
  ["README.md", "# Tiny\nA tiny project.\n"],
  ["src/main.ts", "greet('world');\n"],
  ["src/util/strings.ts", "export const greet = (name: string) => 'hello ' + name;\n"],
  ["docs/guide.md", "Guide, first draft.\n"],
]);
for (const [path, content] of initial) {
  repo.write(path, content);
}
const c1 = commit("Initial import");
console.log(`after c1: ${store.size} objects: 4 blobs, 4 trees and the commit`);
repo.write("src/main.ts", "greet('world');\nfarewell('world');\n");
repo.write("src/util/dates.ts", "export const epoch = 0;\n");
const c2 = commit("Add a farewell and dates");
showDiff(c1, c2);

repo.createBranch("feature", "HEAD");
repo.checkout("feature");
repo.write("docs/guide.md", "Guide, second draft.\nSee the API pages.\n");
repo.write("docs/api/index.md", "API index\n");
commit("Document the API");
repo.remove("README.md");
repo.write("src/util/math.ts", "export const double = (x: number) => 2 * x;\n");
const c4 = commit("Drop the README, add math");
repo.checkout("main");
repo.write("LICENSE", "Public domain.\n");
repo.write("src/util/strings.ts", "export const greet = (name: string) => 'hi ' + name;\n");
const c5 = commit("License and a shorter greeting");
showDiff(c2, c4);
console.log(`merge base of main and feature: ${label(repo.mergeBase(c5, c4) ?? "none")}`);
attempt("merge feature into main", () => merge("feature"));
const c6 = repo.resolve("main");
showDiff(c5, c6);
showDiff(c4, c6);
attempt("merge feature again", () => merge("feature"));
repo.checkout("feature");
attempt("merge main into feature", () => merge("main"));

repo.createBranch("left", "HEAD");
repo.createBranch("right", "HEAD");
repo.checkout("left");
repo.write("src/main.ts", "greet('left');\n");
repo.remove("docs/guide.md");
repo.write("notes.txt", "left notes\n");
const c7 = commit("Left: new greeting, no guide, notes");
repo.checkout("right");
repo.write("src/main.ts", "greet('right');\n");
repo.write("docs/guide.md", "Guide, third draft.\n");
repo.write("notes.txt", "right notes\n");
repo.write("src/util/math.ts", "export const double = (x: number) => x + x;\n");
commit("Right: another greeting, guide edited, notes, math");
attempt("merge left into right", () => merge("left"));
repo.checkout("left");
attempt("merge right into left", () => merge("right"));
console.log(`left is still at c7: ${repo.resolve("left") === c7}`);
repo.checkout("right");
repo.write("src/main.ts", "greet('left');\n");
repo.remove("docs/guide.md");
repo.write("notes.txt", "left notes\n");
commit("Right: adopt left's choices");
repo.checkout("left");
attempt("merge right into left", () => merge("right"));
showDiff(c7, repo.resolve("left"));

const history = repo.log("left").map(([id, c]) => `${label(id)}(${c.parents.map(label).join("+")})`);
console.log(`log left: ${history.join(" ")}`);
const tips = ["main", "feature", "left", "right"].map((name) => `${name} ${label(repo.resolve(name))}`);
console.log(`branches: ${tips.join(", ")}`);

attempt(`checkout ${c1.slice(0, 6)}`, () => checkout(c1.slice(0, 6)));
let restored = repo.files().length === initial.size;
for (const [path, content] of initial) {
  restored = restored && repo.read(path) === content;
}
console.log(`files: ${repo.files().join(" ")}; same as the first snapshot: ${restored}`);
attempt("checkout nope", () => checkout("nope"));
attempt("commit without changes", () => commit("Nothing new"));
attempt("commit src//x.ts", () => {
  repo.write("src//x.ts", "");
  return commit("Bad path");
});
attempt("branch feature", () => repo.createBranch("feature", "HEAD"));
attempt("read c1 as a blob", () => store.blob(c1).content);
console.log(`store: ${store.size} objects, ${store.verify()} verified by re-hashing`);
