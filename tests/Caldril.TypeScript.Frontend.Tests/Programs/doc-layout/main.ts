import { render, toDoc } from "./layout.ts";
import type { Style } from "./layout.ts";
import { ReadError, Reader } from "./reader.ts";
import { countLeaves, depth, lookup } from "./value.ts";
import type { Value } from "./value.ts";

const SOURCE = `{
  name: "tide-gauge", version: 3, enabled: true,
  "poll interval": 2.5,
  stations: [
    { id: "HW1", position: [51.5, -0.12], tags: ["river", "tidal"], offset: null },
    { id: "LW9", position: [50.1, -5.53], tags: [], offset: -0.25, },
  ],
  thresholds: { warn: 4.2, alarm: 5, note: "above \\"datum\\"\\n(see chart)" },
  matrix: [[1, 0, 0], [0, 1, 0], [0, 0, 1]],
}`;

const compact: Style = { indent: 2, bareKeys: true, sortKeys: false };
const strict: Style = { indent: 4, bareKeys: false, sortKeys: true };

const config = new Reader(SOURCE).read();
console.log("depth " + String(depth(config)) + ", leaves " + String(countLeaves(config)));

console.log("-- width 60");
console.log(render(toDoc(config, compact), 60));

const matrix = lookup(config, ["matrix"]);
if (matrix !== undefined) {
  for (const width of [40, 20]) {
    console.log("-- matrix at width " + String(width));
    console.log(render(toDoc(matrix, compact), width));
  }
}

console.log("-- strict style, thresholds only, width 40");
const thresholds = lookup(config, ["thresholds"]);
if (thresholds !== undefined) {
  console.log(render(toDoc(thresholds, strict), 40));
}

function describe(value: Value | undefined): string {
  return value === undefined ? "(missing)" : render(toDoc(value, compact), 80);
}

console.log("-- lookups");
console.log("stations[1].id = " + describe(lookup(config, ["stations", 1, "id"])));
console.log("stations[0].position[1] = " + describe(lookup(config, ["stations", 0, "position", 1])));
console.log("thresholds.note = " + describe(lookup(config, ["thresholds", "note"])));
console.log("stations[2] = " + describe(lookup(config, ["stations", 2])));
console.log("name.length = " + describe(lookup(config, ["name", "length"])));

console.log("-- round trip");
const narrow = render(toDoc(config, strict), 20);
const again = new Reader(narrow).read();
console.log("lines at width 20: " + String(narrow.split("\n").length));
console.log("same when re-read: " + String(render(toDoc(again, strict), 200) === render(toDoc(config, strict), 200)));

console.log("-- errors");
const broken = [
  "",
  "[1, 2",
  "{a: 1, a: 2}",
  "{a 1}",
  '"open',
  "[1 2]",
  "nil",
  '"bad \\q escape"',
];
for (const source of broken) {
  try {
    new Reader(source).read();
    console.log("read without error: " + source);
  } catch (error) {
    if (error instanceof ReadError) {
      console.log("<" + source + ">" + " -> " + error.message);
    } else {
      throw error;
    }
  }
}
