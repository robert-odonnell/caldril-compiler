// What a program emits on Node: its types stripped, `result` an array. A set of programs, each once, with what Node gives.
import { stripTypeScriptTypes } from "node:module";
import vm from "node:vm";

const text = got => JSON.stringify(got);

// What is emitted is kept as it is then.
const kept = v => v === undefined ? "UNDEFINED" : JSON.parse(JSON.stringify(v) ?? '"UNDEFINED"');

/** The first line of every program: each value it emits is one line of JSON. */
export const PRELUDE = `const result = { emit(value: unknown): void { console.log(value === undefined ? '"UNDEFINED"' : JSON.stringify(value)); } };\n`;

export function onNode(source) {
  const got = [];
  try {
    vm.runInNewContext(stripTypeScriptTypes(source), { result: { emit: v => got.push(kept(v)) } });
    return text(got);
  } catch (e) { return "NODE " + e; }
}

/** The same for a program with a top-level await, or with class syntax Node does not strip but translates. */
export async function onNodeAsync(source) {
  const got = [];
  try {
    const js = stripTypeScriptTypes(source, { mode: "transform" });
    await vm.runInNewContext(`(async () => {\n${js}\n})()`, { result: { emit: v => got.push(kept(v)) } }, { timeout: 5000 });
    return text(got);
  } catch (e) { return "NODE " + e; }
}

export class Programs {
  list = [];
  skipped = 0;
  #seen = new Set();
  /** Adds a program unless its text is in the set already. id: "operand|position|…", its first part being its form. */
  add(id, source) {
    if (this.#seen.has(source)) return;
    const expect = onNode(source);
    if (expect.startsWith("NODE ")) throw new Error(`${id}: ${expect}\n${source}`);
    this.#keep(id, source, expect);
  }
  /** The same for a generated program that may await, or fail on Node: one that fails is left out. */
  async addOrSkip(id, source) {
    if (this.#seen.has(source)) return;
    const expect = await onNodeAsync(source);
    if (expect.startsWith("NODE ")) { this.skipped++; if (process.env.SKIPPED) console.log(`${id}: ${expect}`); }
    else this.#keep(id, source, expect);
  }
  #keep(id, source, expect) {
    this.#seen.add(source);
    this.list.push({ id, source: PRELUDE + source, expect });
  }
}

/** Where a body stands. A body ends in its emits. */
export const contexts = {
  top: b => b,
  called: b => `function main(): void {\n${b}\n}\nmain();`,
  callback: b => `[1].forEach(() => {\n${b}\n});`,
  mapped: b => `const done = [1].map(one => {\n${b}\nreturn one;\n});\nresult.emit(done.length);`,
  method: b => `class Runner {\nrun(): void {\n${b}\n}\n}\nnew Runner().run();`,
  loop: b => `for (const turn of [1]) {\n${b}\nif (turn > 5) break;\n}`,
  async: b => `async function main(): Promise<void> {\n${b}\n}\nawait main();`,
  generic: b => `function main<Q>(given: Q): Q {\n${b}\nreturn given;\n}\nresult.emit(main(1));`,
  generator: b => `function* main(): Generator<number> {\nyield 1;\n${b}\nyield 2;\n}\nfor (const step of main()) result.emit(step);`,
  held: b => `const held: (() => void)[] = [];\nfor (let turn = 0; turn < 2; turn++) held.push(() => {\n${b}\nresult.emit(turn);\n});\nfor (const go of held) go();`,
  finally: b => `function main(): number {\ntry {\n${b}\nreturn 1;\n} finally { result.emit("end"); }\n}\nresult.emit(main());`,
  statics: b => `class Runner {\nstatic done = 0;\nstatic {\n${b}\nRunner.done = 1;\n}\n}\nresult.emit(Runner.done);`,
};
