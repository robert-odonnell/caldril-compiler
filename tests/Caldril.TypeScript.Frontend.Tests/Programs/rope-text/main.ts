import { LEAF_MAX } from "./nodes.ts";
import { Rope, RopeRangeError } from "./rope.ts";
import { applyToRope, applyToText, describeEdit, Lcg, quote, randomEdit } from "./script.ts";
import type { Edit } from "./script.ts";

const SOURCE = [
  "The harbour wakes before the town.",
  "Ropes creak, gulls argue, engines cough.",
  "",
  "A ferry leaves at six; another at nine.",
  "Nobody counts the small boats.",
].join("\n");

function shape(rope: Rope): string {
  const s = rope.stats();
  return `length ${s.length}, lines ${s.lines}, depth ${s.depth}, leaves ${s.leaves} of ${s.shortest}..${s.longest}`;
}

/** Compares a rope with the plain string it should equal: text, length, lines and every line start. */
function differences(rope: Rope, text: string): number {
  let wrong = 0;
  if (rope.toString() !== text) wrong++;
  if (rope.length !== text.length) wrong++;
  const lines = text.split("\n");
  if (rope.lineCount !== lines.length) return wrong + 1;
  let start = 0;
  lines.forEach((line, index) => {
    if (rope.lineStart(index) !== start || rope.line(index) !== line) wrong++;
    if (rope.lineAt(start) !== index || rope.lineAt(start + line.length) !== index) wrong++;
    start += line.length + 1;
  });
  return wrong;
}

console.log(`-- a rope over fixed text, leaves of at most ${LEAF_MAX} characters`);
let rope = Rope.from(SOURCE);
let text = SOURCE;
console.log(`${shape(rope)}, minimal depth ${rope.stats().minimal}`);
const chunks: string[] = [];
let chunkTotal = 0;
rope.forEachChunk((chunk, offset) => {
  if (offset < 3 * LEAF_MAX) chunks.push(quote(chunk));
  chunkTotal += chunk.length;
});
console.log(`first chunks ${chunks.join(" ")}; all chunks hold ${chunkTotal} characters`);
console.log(`charAt 4 ${quote(rope.charAt(4))}, charAt 34 ${quote(rope.charAt(34))}, last ${quote(rope.charAt(rope.length - 1))}`);
console.log(`slice 4..11 ${quote(rope.slice(4, 11).toString())}, slice 30..41 ${quote(rope.slice(30, 41).toString())}`);
let charsWrong = 0;
for (let i = 0; i < text.length; i++) {
  if (rope.charAt(i) !== text[i]) charsWrong++;
}
console.log(`${text.length} characters read one by one, ${charsWrong} differ; ${differences(rope, text)} differences from the string`);

console.log("-- line index");
for (let line = 0; line < rope.lineCount; line++) {
  console.log(`line ${line} starts at ${String(rope.lineStart(line)).padStart(3)}: ${quote(rope.line(line))}`);
}
console.log(`offset 34 is on line ${rope.lineAt(34)}, 35 on line ${rope.lineAt(35)}, 76 on line ${rope.lineAt(76)}, 77 on line ${rope.lineAt(77)}`);

console.log("-- an edit script, checked against a plain string after every step");
const script: Edit[] = [
  { kind: "insert", at: 4, text: "old " },
  { kind: "replace", start: 39, end: 44, text: "Hawsers" },
  { kind: "delete", start: 60, end: 75 },
  { kind: "append", text: "\nThe tide does." },
  { kind: "move", start: 0, end: 39, to: 28 },
  { kind: "insert", at: 0, text: "Log\n===\n" },
  { kind: "rebalance" },
  { kind: "delete", start: 0, end: 8 },
];
script.forEach((edit, index) => {
  const before = rope;
  rope = applyToRope(rope, edit);
  text = applyToText(text, edit) ?? text;
  const kept = rope.sharedLeaves(before);
  console.log(`${index + 1} ${describeEdit(edit)}: ${shape(rope)} (${kept} kept), ${differences(rope, text)} differences`);
});
for (let line = 0; line < rope.lineCount; line++) {
  console.log(`  | ${rope.line(line)}`);
}

console.log("-- edits outside the text are refused and leave the rope as it was");
const refused: Edit[] = [
  { kind: "insert", at: text.length + 1, text: "?" },
  { kind: "delete", start: 10, end: 500 },
  { kind: "delete", start: 30, end: 20 },
  { kind: "move", start: 0, end: 5, to: text.length },
  { kind: "replace", start: -1, end: 3, text: "?" },
];
for (const edit of refused) {
  try {
    rope = applyToRope(rope, edit);
    console.log(`${describeEdit(edit)}: accepted`);
  } catch (error) {
    if (!(error instanceof RopeRangeError)) throw error;
    const model = applyToText(text, edit) === undefined ? "the string model refuses it too" : "the string model accepts it";
    console.log(`${describeEdit(edit)}: ${error.name} in ${error.message}; ${model}`);
  }
}
function probe(title: string, read: () => string): void {
  try {
    console.log(`${title}: ${read()}`);
  } catch (error) {
    if (!(error instanceof RopeRangeError)) throw error;
    console.log(`${title}: ${error.name} at ${error.position}, limit ${error.limit}`);
  }
}
probe("charAt -1", () => quote(rope.charAt(-1)));
probe(`charAt ${rope.length}`, () => quote(rope.charAt(rope.length)));
probe("lineStart 9", () => String(rope.lineStart(9)));
probe("slice 2.5..4", () => quote(rope.slice(2.5, 4).toString()));
console.log(`still ${shape(rope)}; ${differences(rope, text)} differences`);

console.log("-- typing at the end makes a deep tree; rebalancing flattens it");
let typed = Rope.from("");
let typedText = "";
for (let n = 1; n <= 40; n++) {
  typedText += n % 6 === 0 ? `item ${n}\n` : `item ${n}, `;
}
for (const key of typedText) {
  typed = typed.concat(Rope.from(key));
}
const packed = typed.rebalance();
console.log(`typed:      ${shape(typed)}, minimal depth ${typed.stats().minimal}; ${differences(typed, typedText)} differences`);
console.log(`rebalanced: ${shape(packed)}, minimal depth ${packed.stats().minimal}; ${differences(packed, typedText)} differences`);
const sameLine = typed.line(3) === packed.line(3);
console.log(`the two share ${packed.sharedLeaves(typed)} leaves; line 3 is ${quote(packed.line(3))} in both: ${sameLine}`);

console.log("-- generated edits");
for (const seed of [5, 77, 2024]) {
  const random = new Lcg(seed);
  let subject = Rope.from(SOURCE);
  let model = SOURCE;
  let applied = 0;
  let rejected = 0;
  let disagreements = 0;
  let wrong = 0;
  let deepest = 0;
  for (let step = 0; step < 200; step++) {
    const edit = randomEdit(random, model.length);
    const expected = applyToText(model, edit);
    try {
      subject = applyToRope(subject, edit);
      applied++;
      if (expected === undefined) disagreements++;
    } catch (error) {
      if (!(error instanceof RopeRangeError)) throw error;
      rejected++;
      if (expected !== undefined) disagreements++;
    }
    model = expected ?? model;
    wrong += step % 10 === 0 ? differences(subject, model) : subject.toString() === model ? 0 : 1;
    deepest = Math.max(deepest, subject.depth);
  }
  console.log(
    `seed ${String(seed).padStart(4)}: ${applied} applied, ${rejected} refused, ${disagreements} disagreements with the model, ` +
      `${wrong} differences; deepest ${deepest}`,
  );
  const tidy = subject.rebalance();
  console.log(`  ends as ${shape(subject)}; rebalanced: depth ${tidy.depth}, leaves ${tidy.stats().leaves}, ${differences(tidy, model)} differences`);
}
