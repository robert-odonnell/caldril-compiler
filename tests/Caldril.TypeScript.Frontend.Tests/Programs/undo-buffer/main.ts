import { position, show } from "./buffer.ts";
import { Editor } from "./editor.ts";

function dump(title: string, editor: Editor): void {
  console.log(title + " [cursor " + show(editor.cursor) + ", revision " + String(editor.buffer.revision) + (editor.modified ? ", modified" : "") + "]");
  for (let i = 0; i < editor.buffer.lineCount; i++) {
    console.log("  " + String(i + 1) + "| " + editor.buffer.line(i));
  }
}

const editor = new Editor("The quick fox\njumps over the dog.", 50);
dump("start", editor);

console.log("-- typing merges into words");
editor.moveTo(0, 9);
for (const key of [" ", "b", "r", "o", "w", "n"]) {
  editor.type(key);
}
editor.moveTo(1, 15);
for (const key of ["l", "a", "z", "y", " "]) {
  editor.type(key);
}
dump("after typing", editor);
console.log("history: " + editor.history().join("; "));

console.log("-- multi-line edits");
editor.insertAt(editor.buffer.end(), "\n\nThe end.");
editor.deleteRange(position(0, 19), position(1, 0));
editor.insertAt(position(0, 19), " cleverly\n");
dump("after edits", editor);
console.log("words: " + String(editor.buffer.wordCount()) + ", lines: " + String(editor.buffer.lineCount));

console.log("-- undo and redo");
editor.markSaved();
const undone: string[] = [];
for (let i = 0; i < 3; i++) {
  undone.push(editor.undo() ?? "(nothing)");
}
console.log("undone: " + undone.join("; "));
dump("three steps back", editor);
console.log("redo: " + (editor.redo() ?? "(nothing)") + "; redoable " + String(editor.redoable));
editor.moveTo(0, 0);
editor.type("Once, ");
console.log("typing clears the redo stack: redoable " + String(editor.redoable) + ", redo gives " + (editor.redo() ?? "(nothing)"));
dump("new branch", editor);

console.log("-- replace all is one step");
const replaced = editor.replaceAll("The", "A");
console.log("replaced " + String(replaced) + ", none found for 'xyz': " + String(editor.replaceAll("xyz", "!")));
dump("after replace", editor);
console.log("undo: " + (editor.undo() ?? "(nothing)"));
console.log("line 1 again: " + editor.buffer.line(0));
console.log("redo: " + (editor.redo() ?? "(nothing)"));

console.log("-- backspace");
editor.moveTo(1, 0);
editor.backspace();
editor.backspace();
dump("joined lines", editor);
editor.undo();
editor.undo();
console.log("restored: " + String(editor.buffer.lineCount) + " lines, line 1 = " + editor.buffer.line(0));

console.log("-- back to the beginning");
let steps = 0;
while (editor.undo() !== undefined) {
  steps++;
}
dump("after " + String(steps) + " more undos", editor);
let redone = 0;
while (editor.redo() !== undefined) {
  redone++;
}
console.log("redone " + String(redone) + " steps, first line: " + editor.buffer.line(0));

console.log("-- a short history forgets");
const small = new Editor("", 3);
for (const word of ["one ", "two ", "three ", "four ", "five "]) {
  small.type(word);
}
let back = 0;
while (small.undo() !== undefined) {
  back++;
}
console.log("undid " + String(back) + " of 5, dropped " + String(small.dropped) + ", left with '" + small.buffer.text() + "'");

console.log("-- invalid edits");
for (const attempt of [
  () => editor.insertAt(position(99, 0), "x"),
  () => editor.insertAt(position(0, 999), "x"),
  () => editor.deleteRange(position(0, 5), position(0, 1)),
  () => editor.buffer.line(-1),
]) {
  const revision = editor.buffer.revision;
  try {
    attempt();
    console.log("accepted");
  } catch (error) {
    console.log("refused: " + (error instanceof RangeError ? error.message : "?") + "; buffer unchanged " + String(editor.buffer.revision === revision));
  }
}
editor.moveTo(99, 99);
console.log("clamped cursor: " + show(editor.cursor) + ", found 'dog' at " + show(editor.buffer.find("dog", position(0, 0)) ?? position(-1, -1)));
