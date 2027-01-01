import { CHAR_CLASSES, classCounts, RUN_KINDS, runsOf, toArray } from "./chars.ts";
import { adler32, fletcher16, utf8Bytes } from "./checksum.ts";
import { letterCounts, letterEntropy, MetricsError, TextMetrics } from "./metrics.ts";
import { syllables } from "./words.ts";

const PRIMER =
  "The cat sat on the mat. It was a warm day, and the sun was high. A dog ran by. " +
  "The cat did not move! Why would it? The mat was soft and the day was long.";

const NOTICE =
  "Dr. Okafor measured 3.5 litres of water into each of the 12 tanks before the trial began. " +
  "The pumps were switched on at noon, and the well-known hum filled the workshop. " +
  "Nobody expected trouble; the equipment had been serviced in March. " +
  "By evening, however, two valves were leaking and the team had to start again.";

const TREATISE =
  "The committee concluded that the proposed regulation would impose considerable administrative burdens " +
  "on smaller organisations. Its implementation, moreover, requires a comprehensive evaluation of existing " +
  "procedures, which the available documentation does not adequately describe. Consequently, the " +
  "recommendation is to postpone the decision until an independent assessment has been completed.";

function fixed(value: number, digits: number): string {
  const text = value.toFixed(digits);
  return Number(text) === 0 ? (0).toFixed(digits) : text;
}

function report(title: string, text: string): void {
  const classes = classCounts(text);
  const classTotal = [...classes.values()].reduce((sum, count) => sum + count, 0);
  const classList = CHAR_CLASSES.map((name) => `${name} ${classes.get(name) ?? 0}`);
  console.log(`== ${title}: ${[...text].length} characters, adler32 ${adler32(text)}`);
  console.log(`classes: ${classList.join(", ")}; sum ${classTotal}`);
  const runs = toArray(runsOf(text));
  const runCounts = RUN_KINDS.map((kind) => `${kind} ${runs.filter((run) => run.kind === kind).length}`);
  const rejoined = runs.map((run) => run.text).join("") === text;
  console.log(`runs: ${runCounts.join(", ")}; rejoined they give the text: ${rejoined}`);
  const metrics = new TextMetrics(title, text);
  console.log(
    `sentences ${metrics.sentences}, words ${metrics.wordCount}, figures ${metrics.numbers.length()}, ` +
      `syllables ${metrics.syllableCount}, of three or more syllables ${metrics.polysyllables}`,
  );
  try {
    const [mean, deviation] = metrics.letterSpread();
    console.log(
      `words per sentence ${fixed(metrics.wordsPerSentence, 2)}, syllables per word ` +
        `${fixed(metrics.syllablesPerWord, 2)}, letters per word ${fixed(mean, 2)}, deviation ${fixed(deviation, 2)}`,
    );
    const grades = `grade ${fixed(metrics.gradeLevel(), 1)}, SMOG ${fixed(metrics.smog(), 1)}`;
    console.log(`reading ease ${fixed(metrics.readingEase(), 1)} (${metrics.band()}), ${grades}`);
    const lengths = toArray(metrics.lengths)
      .map((count, letters) => (count > 0 ? `${letters}:${count}` : ""))
      .filter((cell) => cell !== "");
    console.log(`word lengths ${lengths.join(" ")}; longest '${metrics.longestWord() ?? ""}'`);
    const top = letterCounts(text).slice(0, 5).map(([letter, count]) => `${letter} ${count}`);
    console.log(`letters: ${top.join(", ")}; entropy ${fixed(letterEntropy(text), 3)} bits`);
  } catch (error) {
    if (!(error instanceof MetricsError)) {
      throw error;
    }
    console.log(`${error.name}: ${error.message}`);
  }
}

report("primer", PRIMER);
report("notice", NOTICE);
report("treatise", TREATISE);

console.log("== edge cases");
report("empty", "");
report("mostly figures", "12, 3.5 and 1,200!");
report("no full stop", "Zoë's café sells tea");

console.log("== runs of a short line");
const line = "Call 555-0199 now, OK?\tBye";
const pieces = toArray(runsOf(line)).map((run) => `${run.kind.slice(0, 1)}${run.start}+${[...run.text].length}`);
console.log(pieces.join(" "));

console.log("== syllable estimates against a dictionary");
const dictionary: [string, number][] = [
  ["the", 1], ["table", 2], ["tables", 2], ["make", 1], ["makes", 1], ["boxes", 2], ["walked", 1], ["wanted", 2],
  ["settled", 2], ["whole", 1], ["people", 2], ["queue", 1], ["reading", 2], ["syllable", 3], ["estimate", 3],
  ["don't", 1], ["well-known", 2], ["rhythm", 2], ["idea", 3], ["science", 2],
];
const estimates = dictionary.map(([word, known]) => {
  const estimate = syllables(word);
  return estimate === known ? `${word} ${estimate}` : `${word} ${estimate} (not ${known})`;
});
for (let from = 0; from < estimates.length; from += 7) {
  console.log(estimates.slice(from, from + 7).join(", "));
}
const agreeing = dictionary.filter(([word, known]) => syllables(word) === known).length;
console.log(`${agreeing} of ${dictionary.length} estimates agree with the dictionary`);

console.log("== checksums of known texts");
console.log(`adler32 Wikipedia ${adler32("Wikipedia")}, empty ${adler32("")}, a ${adler32("a")}`);
const fletcher = ["abcde", "abcdef", "abcdefgh"].map((text) => `${text} ${fletcher16(text)}`);
console.log(`fletcher16 ${fletcher.join(", ")}`);
const cafe = "café";
console.log(`utf-8 bytes of cafe with an acute e: ${utf8Bytes(cafe).join(" ")}; adler32 ${adler32(cafe)}`);
