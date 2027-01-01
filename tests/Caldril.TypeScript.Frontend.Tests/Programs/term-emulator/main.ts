import { Parser } from "./parser.ts";
import { Screen } from "./screen.ts";

function run(screen: Screen, chunks: ReadonlyArray<string>): Screen {
  const parser = new Parser((action) => screen.apply(action));
  for (const chunk of chunks) {
    parser.feed(chunk);
  }
  parser.finish();
  return screen;
}

// Prints the rows between bars; a row with attributes is followed by its attribute line.
function show(title: string, screen: Screen): void {
  const [row, col] = screen.cursor;
  console.log(`${title}: cursor at row ${row}, column ${col}`);
  for (let r = 0; r < screen.rows; r++) {
    console.log(`  |${screen.text(r)}|`);
    const marks = screen.marks(r);
    if (marks !== ".".repeat(screen.cols)) {
      console.log(`  |${marks}|`);
    }
  }
}

function fingerprint(screen: Screen): string {
  const marks: string[] = [];
  for (let r = 0; r < screen.rows; r++) {
    marks.push(screen.marks(r));
  }
  const [row, col] = screen.cursor;
  return `${screen.compact()}/${marks.join("|")}/${row},${col}/${screen.problems.join("|")}`;
}

const plain = "Hello, world! wrapping\r\nTab\tX\tY\r\nabc\b\bZ\r\nlast line that scrolls";
show("text, wrap, tabs, backspace, scrolling", run(new Screen(4, 12), [plain]));

const fill = [1, 2, 3, 4].map((r) => `\x1b[${r};1Habcdefghijkl`).join("");
const erasing = new Screen(4, 12);
run(erasing, [fill, "\x1b[2;5H\x1b[K", "\x1b[3;5H\x1b[1K", "\x1b[4;1H\x1b[2K"]);
run(erasing, ["\x1b[1;1H\x1b[99C\x1b[5D*", "\x1b[99B\x1b[A\x1b[3D#"]);
show("cursor movement and erase in line", erasing);
const displays: string[] = [];
for (const sequence of ["\x1b[2;3H\x1b[J", "\x1b[1;4H\x1b[1J", "\x1b[2J"]) {
  displays.push(`[${run(erasing, [sequence]).compact()}]`);
}
console.log(`erase in display, modes 0, 1, 2: ${displays.join(" ")}`);
const redraw = run(new Screen(1, 16), ["Loading 10%\rLoading 50%\r\x1b[KDone\x07"]);
const overwrite = run(new Screen(1, 16), ["Loading 100%\rDone"]);
console.log(`carriage return: with erase [${redraw.compact()}], without [${overwrite.compact()}]`);

const styled =
  "\x1b[1mbold\x1b[0m \x1b[4munder\x1b[24m \x1b[31mred\x1b[1mRED\x1b[0m \x1b[7minv\x1b[27m " +
  "\x1b[32;44mg/b\x1b[m \x1b[45mbg\x1b[49m \x1b[1;4mBU\x1b[m \x1b[99;36mc";
const colours = run(new Screen(1, 34), [styled]);
show("graphic rendition", colours);
console.log(`  problems: ${colours.problems.join("; ")}`);

const saving = "\x1b[1;3H\x1b[1;33m\x1b7\x1b[2;10H\x1b[0mfar\x1b8here";
show("save and restore cursor", run(new Screen(2, 16), [saving]));
const unsaved = run(new Screen(2, 16), ["\x1b[2;5H\x1b[4mabc\x1b8X"]);
console.log(`restore without a save goes home: [${unsaved.compact()}] marks [${unsaved.marks(0).slice(0, 4)}]`);

const region = new Screen(6, 8);
const steps: ReadonlyArray<[string, string]> = [
  ["six lines", [1, 2, 3, 4, 5, 6].map((n) => `\x1b[${n};1Hline ${n}`).join("")],
  ["region 2-5, line feed at its bottom", "\x1b[2;5r\x1b[5;1H\nnew"],
  ["reverse index at its top", "\x1b[2;1H\x1bMtop"],
  ["insert 2 lines at row 3", "\x1b[3;1H\x1b[2L"],
  ["delete 1 line at row 2", "\x1b[2;1H\x1b[M"],
  ["line feeds on row 6, below the region", "\x1b[6;1H\n\nX"],
  ["insert on row 1, above the region", "\x1b[1;1H\x1b[3L"],
  ["bad region 5;2, then full screen and a line feed", "\x1b[5;2r\x1b[r\x1b[6;1H\n"],
];
for (const [label, input] of steps) {
  console.log(`${label}: [${run(region, [input]).compact()}]`);
}
console.log(`  problems: ${region.problems.join("; ")}`);

// Splitting the stream anywhere, even inside a sequence, must not change the result.
const stream =
  "wrap around\x1b[1;31mR\x1b[0m\r\n\x1b7\x1b[3;5Hxy\x1b8z\x1b[2;4r\x1b[4;1H\nq\tr\x1b[1;:m\x1b[4mU\x1b[3D\x1b[1K\x1bZ\x1b[5";
const points = Array.from(stream);
const whole = fingerprint(run(new Screen(5, 10), [stream]));
let agreeing = 0;
for (let cut = 1; cut < points.length; cut++) {
  const halves = [points.slice(0, cut).join(""), points.slice(cut).join("")];
  agreeing += fingerprint(run(new Screen(5, 10), halves)) === whole ? 1 : 0;
}
const single = fingerprint(run(new Screen(5, 10), points)) === whole;
console.log(`${points.length} code points: ${agreeing} of ${points.length - 1} two-way splits agree; one at a time: ${single}`);
const unsplit = run(new Screen(5, 10), [stream]);
console.log(`  [${unsplit.compact()}] marks of row 3 [${unsplit.marks(3)}], ${unsplit.problems.length} problems`);

const broken =
  "ab\x1b[1;:5Hcd\x1bZef\x1b[3\x1b[1mG\x1b[5\nh\x01i\x1b[1;2;3;4;5;6;7;8;9mj\x1b[?25l\x1b[5zk\x1b[4";
const damaged = run(new Screen(2, 12), [broken]);
show("malformed sequences are skipped", damaged);
for (const problem of damaged.problems) {
  console.log(`  ${problem}`);
}
