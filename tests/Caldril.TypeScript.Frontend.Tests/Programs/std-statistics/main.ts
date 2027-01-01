import { Sample, correlation } from "./stats.ts";

function fixed(value: number, places = 3): string {
  const factor = Math.pow(10, places);
  return String(Math.round(value * factor) / factor);
}

const heights = new Sample().add(162, 175, 181, 158, 169, 190, 172, 166, 177, 184, 171, 163);
console.log(`heights: n=${heights.count}, sum=${heights.sum()}`);
console.log(`mean ${fixed(heights.mean())}, median ${fixed(heights.median())}, sd ${fixed(heights.standardDeviation())}`);
console.log(`quartiles ${fixed(heights.percentile(25))} / ${fixed(heights.percentile(75))}, range ${heights.sorted().at(0)}..${heights.sorted().at(-1)}`);
console.log(`contains 190: ${heights.has(190)}, contains 200: ${heights.has(200)}`);
for (const bucket of heights.histogram(4)) {
  console.log(`  ${fixed(bucket.from, 1).padStart(6)} - ${fixed(bucket.to, 1).padEnd(6)} ${"#".repeat(bucket.count)}`);
}

const growth = new Sample().add(1.05, 1.12, 0.97, 1.08, 1.21);
console.log(`growth: arithmetic mean ${fixed(growth.mean(), 4)}, geometric mean ${fixed(growth.geometricMean(), 4)}`);

const magnitudes = [3, 42, 512, 9000, 125000, 7.5e6];
console.log(`orders of magnitude: ${magnitudes.map((m) => Math.floor(Math.log10(m))).join(" ")}`);
console.log(`bits needed: ${[1, 2, 255, 256, 65535].map((v) => Math.ceil(Math.log2(v + 1))).join(" ")}`);

const hours = [1, 2, 3, 4, 5, 6, 7, 8];
const scores = [52, 55, 61, 64, 70, 74, 79, 85];
const noise = [70, 40, 90, 20, 60, 80, 30, 50];
console.log(`correlation hours/scores ${fixed(correlation(hours, scores))}, hours/noise ${fixed(correlation(hours, noise))}`);

const tally = new Map<string, number>();
for (const word of "a b a c b a d c a".split(" ")) {
  tally.set(word, (tally.get(word) ?? 0) + 1);
}
console.log(`tally: ${tally.size} keys, a=${tally.get("a") ?? 0}, c=${tally.get("c") ?? 0}, z=${tally.get("z") ?? 0}`);
