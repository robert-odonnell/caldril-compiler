import { AhoCorasick, PatternError, StreamMatcher, chunksOf, compareMatches, sameMatches } from "./automaton.ts";
import type { Match } from "./automaton.ts";
import { MotifCounter, SequenceError, WordFilter, randomSequence, reverseComplement } from "./apps.ts";
import type { Motif } from "./apps.ts";
import { kmpSearch, naiveMatches, naiveSearch, prefixTable, sameNumbers } from "./kmp.ts";

function show(automaton: AhoCorasick, matches: ReadonlyArray<Match>): string {
  if (matches.length === 0) {
    return "(none)";
  }
  return matches.map((match) => `${automaton.patterns[match.pattern]}@${match.start}`).join(" ");
}

function describe(automaton: AhoCorasick): string {
  const size = automaton.size;
  return (
    `${automaton.patterns.length} patterns, ${size.nodes} nodes, ${size.transitions} transitions, ` +
    `depth ${size.depth}, failure links off the root ${size.failureLinks}, output links ${size.outputLinks}`
  );
}

function links(automaton: AhoCorasick, prefixes: ReadonlyArray<string>): string {
  const parts: string[] = [];
  for (const prefix of prefixes) {
    const found = automaton.linksOf(prefix);
    if (found === undefined) {
      parts.push(`${prefix} is not a node`);
      continue;
    }
    const [fail, output] = found;
    const target = fail === "" ? "root" : fail;
    parts.push(output === "" ? `${prefix} -> ${target}` : `${prefix} -> ${target} (reports ${output})`);
  }
  return parts.join(", ");
}

// The classic dictionary.
const classic = new AhoCorasick(["he", "she", "his", "hers"]);
console.log(`he/she/his/hers: ${describe(classic)}`);
console.log(`  failure links: ${links(classic, ["sh", "she", "his", "her", "hers", "shy"])}`);
console.log(`  "ushers": ${show(classic, classic.search("ushers"))}`);
const stream = new StreamMatcher(classic);
const pieces = ["us", "he", "rs h", "is"].map((chunk) => `"${chunk}" ${show(classic, stream.feed(chunk))}`);
console.log(`  fed in pieces: ${pieces.join(" | ")}; ${stream.consumed} symbols read`);

// Overlapping occurrences are all reported.
const runs = new AhoCorasick(["a", "aa", "aaa"]);
const inRun = runs.search("aaaa");
console.log(`a/aa/aaa in "aaaa": ${inRun.length} matches in order of arrival: ${show(runs, inRun)}`);
const nested = new AhoCorasick(["abab", "ab", "bab", "b", "abc"]);
const inNested = [...nested.search("ababab")].sort(compareMatches);
console.log(`abab/ab/bab/b/abc in "ababab": ${show(nested, inNested)}`);
console.log(`  failure links: ${links(nested, ["ab", "abab", "ba", "bab", "abc"])}`);

// One text, many chunkings.
const words = ["sea", "shell", "shells", "sells", "she", "ells", "shore", "sure", "the", "he", "ore", "s"];
const tongue = "she sells sea shells by the sea shore; the shells she sells are sea shells for sure";
const dictionary = new AhoCorasick(words);
const whole = dictionary.search(tongue);
const reference = naiveMatches(tongue, words);
console.log(`tongue twister: ${describe(dictionary)}`);
console.log(
  `  ${tongue.length} symbols, ${whole.length} matches; a naive search finds ${reference.length}, ` +
    `the same set: ${sameMatches(whole, reference)}`,
);
const perWord = words.map((word, index) => `${word} ${whole.filter((match) => match.pattern === index).length}`);
console.log(`  counts: ${perWord.join(", ")}`);
const plans: ReadonlyArray<ReadonlyArray<number>> = [[1], [7], [3, 1, 4, 1, 5], [40], [100]];
const outcomes: string[] = [];
for (const plan of plans) {
  const matcher = new StreamMatcher(dictionary);
  const collected: Match[] = [];
  const chunks = chunksOf(tongue, plan);
  for (const chunk of chunks) {
    collected.push(...matcher.feed(chunk));
  }
  const identical =
    collected.length === whole.length &&
    collected.every((match, i) => compareMatches(match, whole[i]) === 0 && match.pattern === whole[i].pattern);
  outcomes.push(`${plan.join("+")} (${chunks.length}) ${identical ? "same" : "DIFFERENT"}`);
}
console.log(`  chunk sizes (and chunks): ${outcomes.join(", ")}`);
const kmpAgrees = words.every((word, index) => {
  const fromAutomaton = whole.filter((match) => match.pattern === index).map((match) => match.start);
  return sameNumbers(kmpSearch(tongue, word).positions, fromAutomaton);
});
console.log(`  a KMP search per word agrees with the single pass: ${kmpAgrees}`);

// Knuth-Morris-Pratt and its prefix table.
for (const pattern of ["abacabab", "aabaaab", "abcabcabc", "aaaa", "abcd"]) {
  console.log(`prefix table of ${pattern}: ${prefixTable(pattern).join(" ")}`);
}
function compare(label: string, text: string, pattern: string): void {
  const fast = kmpSearch(text, pattern);
  const slow = naiveSearch(text, pattern);
  const where = fast.positions.length === 0 ? "nowhere" : `at ${fast.positions.join(",")}`;
  console.log(
    `${label}: ${where}; ${fast.comparisons} comparisons with KMP, ${slow.comparisons} naive, ` +
      `same positions: ${sameNumbers(fast.positions, slow.positions)}`,
  );
}
compare("aaab in a^40 b", `${"a".repeat(40)}b`, "aaab");
compare("abab in abababab", "abababab", "abab");
compare("shells in the twister", tongue, "shells");

// A word filter.
const message = "Heck, the darned classic shell script went to hell: assess the class, you ass! HECK.";
const listed = ["ass", "darn", "heck", "hell", "shell"];
function filterLine(label: string, filter: WordFilter): void {
  const report = filter.apply(message);
  const hits = [...report.hits].map(([word, count]) => `${word} ${count}`).sort();
  console.log(`${label}: ${report.text}`);
  console.log(`  ${report.maskedSymbols} symbols masked; hits: ${hits.join(", ")}`);
}
console.log(`message:     ${message}`);
filterLine("anywhere   ", new WordFilter(listed));
filterLine("whole words", new WordFilter(listed, { wholeWords: true, maskSymbol: "#" }));

// DNA motifs on both strands.
const motifs: ReadonlyArray<Motif> = [
  { name: "TATA box", bases: "TATAAA" },
  { name: "EcoRI site", bases: "GAATTC" },
  { name: "CpG", bases: "CG" },
  { name: "poly-A", bases: "AAAA" },
  { name: "start codon", bases: "ATG" },
  { name: "GATTACA", bases: "GATTACA" },
];
const planted = [randomSequence(280, 20261), "GAATTC", randomSequence(250, 77), "TGTAATC", randomSequence(180, 5), "TATAAAA"];
const genome = planted.join("");
const counter = new MotifCounter(motifs);
for (const line of chunksOf(genome, [60])) {
  counter.feed(line);
}
console.log(`DNA: ${counter.basesRead} bases read in lines of 60; ${motifs.length} motifs counted on both strands`);
let allAgree = true;
for (const count of counter.report()) {
  const mirrored = reverseComplement(count.motif.bases);
  const forward = naiveSearch(genome, count.motif.bases).positions;
  const reverse = count.palindrome ? [] : naiveSearch(genome, mirrored).positions;
  allAgree = allAgree && forward.length === count.forward && reverse.length === count.reverse;
  const other = count.palindrome ? "the same on both strands" : `${mirrored} x ${count.reverse}`;
  const first = forward.length === 0 ? "" : `, first at ${forward[0]}`;
  const found = `${count.motif.bases.padEnd(7)} x ${String(count.forward).padStart(2)}`;
  console.log(`  ${count.motif.name.padEnd(11)} ${found}, ${other}${first}`);
}
console.log(`  every count agrees with a naive scan for each strand: ${allAgree}`);

// Rejected input.
function attempt(label: string, action: () => void): void {
  try {
    action();
    console.log(`${label}: accepted`);
  } catch (error) {
    if (error instanceof PatternError) {
      console.log(`${label}: ${error.name} (${error.kind}, index ${error.index}): ${error.message}`);
    } else if (error instanceof SequenceError) {
      console.log(`${label}: ${error.name} at ${error.position}: ${error.message}`);
    } else {
      throw error;
    }
  }
}
attempt("empty pattern", () => new AhoCorasick(["GAT", "", "ACA"]));
attempt("duplicate pattern", () => new AhoCorasick(["sea", "shell", "sea"]));
attempt("filter words differing by case", () => new WordFilter(["darn", "Heck", "heck"]));
attempt("unknown base in a motif", () => new MotifCounter([{ name: "ambiguous", bases: "GANTC" }]));
attempt("unknown base in the second chunk", () => {
  const strict = new MotifCounter(motifs);
  strict.feed("ACGTACGT");
  strict.feed("TTNA");
});
attempt("a pattern inside another", () => new AhoCorasick(["sea", "seas", "eas"]));
