import { collatz, digits, fibonacci, primes } from "./apps.ts";
import { clockOf, LOG_LINES, parseLine } from "./logs.ts";
import type { LogEntry } from "./logs.ts";
import { Seq, SeqError } from "./seq.ts";
import { cycle, iterate, Meter, metered, naturals, range } from "./sources.ts";

const list = <T extends number | string>(items: ReadonlyArray<T>): string => items.join(" ");
const groups = (items: Seq<number[]>): string => items.map((group) => `[${list(group)}]`).toArray().join(" ");
const orNone = (value: number | undefined): string => (value === undefined ? "none" : String(value));

console.log("-- nothing is computed until it is asked for");
const meter = new Meter();
const counted = metered(naturals(), meter);
const evenSquares = counted
  .map((n) => n * n)
  .filter((square) => square % 2 === 0)
  .take(5);
console.log(`pipeline built over the naturals: ${meter.take()} pulled`);
console.log(`first five even squares: ${list(evenSquares.toArray())}; ${meter.take()} pulled`);
console.log(`the same sequence again: ${list(evenSquares.toArray())}; ${meter.take()} pulled`);
const above = counted.map((n) => n * 7).find((n) => n > 100);
console.log(`first multiple of 7 above 100: ${orNone(above)}; ${meter.take()} pulled`);
console.log(`naturals below 5: ${list(counted.takeWhile((n) => n < 5).toArray())}; ${meter.take()} pulled`);
console.log(`after dropping 1000: ${orNone(counted.drop(1000).first())}; ${meter.take()} pulled; take(0) has ${counted.take(0).count()}; ${meter.take()} pulled`);
const tagged = counted.zip(cycle(["a", "b", "c"])).map(([n, tag]) => `${n}${tag}`);
console.log(`zipped with a cycle: ${list(tagged.take(7).toArray())}; ${meter.take()} pulled`);

console.log("-- operators");
console.log(`chunks of 4: ${groups(range(1, 11).chunk(4))}; windows of 3: ${groups(range(1, 7).window(3))}`);
const readings = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3];
const smoothed = Seq.from(readings).window(4).map((frame) => frame.reduce((a, b) => a + b, 0) / 4);
console.log(`moving average of 4 over ${list(readings)}: ${list(smoothed.toArray())}`);
console.log(`flatMap n -> 0..n-1: ${list(range(1, 5).flatMap((n) => range(0, n)).toArray())}`);
const runningMax = Seq.from(readings).scan(0, (highest, value) => Math.max(highest, value));
console.log(`running totals: ${list(range(1, 9).scan(0, (total, n) => total + n).toArray())}; running maximum: ${list(runningMax.toArray())}`);
const spins = metered(cycle([3, 1, 3, 2, 1, 4]), meter).take(20).distinct();
console.log(`distinct of 20 from a cycle: ${list(spins.toArray())}; ${meter.take()} pulled`);
const towns = ["Aarhus", "Bergen", "Arles", "Cork", "Brest", "Cadiz", "Dover"];
console.log(`one town per initial: ${list(Seq.from(towns).distinctBy((town) => town[0]).toArray())}`);
console.log(`concat then drop 2: ${list(range(0, 3).concat(range(10, 13)).drop(2).toArray())}; by threes from 20 down: ${list(iterate(20, (n) => n - 3).takeWhile((n) => n > 0).toArray())}`);
const doubling = iterate(1, (n) => n * 2);
console.log(`doubling: ${list(doubling.take(11).toArray())}; first above a million: ${orNone(doubling.find((n) => n > 1000000))}`);
console.log(`digits of 90210, lowest first: ${list(digits(90210).toArray())}; digit sum of 2^15: ${digits(32768).reduce(0, (total, digit) => total + digit)}`);
const byRemainder = range(1, 21).groupBy((n) => n % 3);
const classes: string[] = [];
for (const [remainder, members] of byRemainder) classes.push(`${remainder}: ${list(members)}`);
console.log(`1..20 grouped by remainder mod 3: ${classes.join(" | ")}`);

console.log("-- primes");
console.log(`first 15: ${list(primes().take(15).toArray())}`);
const below1000 = primes().takeWhile((prime) => prime < 1000);
console.log(`100th: ${orNone(primes().drop(99).first())}; below 1000: ${below1000.count()}; first above 1000: ${orNone(primes().find((p) => p > 1000))}`);
const twins = primes()
  .takeWhile((prime) => prime < 100)
  .window(2)
  .filter(([low, high]) => high - low === 2)
  .map(([low, high]) => `${low}-${high}`);
console.log(`twin primes below 100: ${list(twins.toArray())}`);
const widest = below1000.window(2).reduce([2, 3], (best, pair) => (pair[1] - pair[0] > best[1] - best[0] ? pair : best));
console.log(`sum below 100: ${primes().takeWhile((p) => p < 100).reduce(0, (total, p) => total + p)}; widest gap below 1000: ${widest[0]} to ${widest[1]}`);

console.log("-- Collatz and Fibonacci");
const from27 = collatz(27);
console.log(`27 reaches 1 in ${from27.count()} steps, peaking at ${from27.reduce(0, (peak, n) => Math.max(peak, n))}; it starts ${list(from27.take(8).toArray())}`);
const longest = range(1, 300)
  .map((start): [number, number] => [start, collatz(start).count()])
  .reduce([1, 0], (best, trial) => (trial[1] > best[1] ? trial : best));
console.log(`longest trajectory from a start below 300: ${longest[0]} with ${longest[1]} steps`);
console.log(`Fibonacci: ${list(fibonacci().take(15).toArray())}`);
const evenSum = fibonacci()
  .takeWhile((value) => value < 4000000)
  .filter((value) => value % 2 === 0)
  .reduce(0, (total, value) => total + value);
const billion = fibonacci().zip(naturals()).find(([value]) => value >= 1000000000);
console.log(`even terms below four million sum to ${evenSum}; first term of ten digits: ${billion === undefined ? "none" : `F(${billion[1]}) = ${billion[0]}`}`);

console.log("-- a log pipeline");
const parsed = Seq.from(LOG_LINES).map(parseLine);
const entries = parsed.collect((result) => (result.ok ? result.entry : undefined));
const rejected = parsed.collect((result) => (result.ok ? undefined : `${result.line} (${result.reason})`));
console.log(`${LOG_LINES.length} lines, ${entries.count()} entries; rejected lines: ${rejected.toArray().join(", ")}`);
const levels: string[] = [];
entries.groupBy((entry) => entry.level).forEach((group, level) => levels.push(`${level} ${group.length}`));
console.log(`by level: ${levels.join(", ")}; services in order of appearance: ${list(entries.map((entry) => entry.service).distinct().toArray())}`);
const failures = entries.filter((entry) => entry.level === "ERROR").groupBy((entry) => entry.service);
const failing: string[] = [];
for (const [service, group] of failures) failing.push(`${service} at ${group.map((entry) => clockOf(entry.minute)).join(" and ")}`);
console.log(`errors: ${failing.join("; ")}`);
const lineMeter = new Meter();
const slow = metered(Seq.from(LOG_LINES), lineMeter)
  .map(parseLine)
  .collect((result) => (result.ok ? result.entry : undefined))
  .filter((entry) => (entry.millis ?? 0) >= 1000)
  .map((entry) => `${clockOf(entry.minute)} ${entry.service} ${entry.millis ?? 0}ms`);
console.log(`first two requests over a second: ${slow.take(2).toArray().join(", ")}; ${lineMeter.take()} lines read`);
console.log(`all: ${slow.toArray().join(", ")}; ${lineMeter.take()} lines read`);
const isError = (entry: LogEntry): boolean => entry.level === "ERROR";
const burst = entries.window(3).find((frame) => frame.every(isError));
console.log(`three errors in a row: ${burst === undefined ? "never" : `${clockOf(burst[0].minute)} to ${clockOf(burst[2].minute)}`}`);
const timings = entries.collect((entry) => entry.millis);
const slowest = timings.reduce(0, (worst, millis) => Math.max(worst, millis));
console.log(`${timings.count()} timed entries, ${orNone(timings.scan(0, (total, millis) => total + millis).last())} ms in all, slowest ${slowest} ms`);
const perBatch = entries.chunk(5).map((batch) => batch.filter(isError).length);
console.log(`errors per batch of five entries: ${list(perBatch.toArray())}`);
const apiTimes = entries.filter((entry) => entry.service === "api").collect((entry) => entry.millis).toArray();
console.log(`api: ${apiTimes.length} timed requests, mean ${(apiTimes.reduce((a, b) => a + b, 0) / apiTimes.length).toFixed(1)} ms`);

console.log("-- refused arguments");
const refusals: [string, () => Seq<number>][] = [
  ["cycle([])", () => cycle<number>([])],
  ["chunk(0)", () => naturals().chunk(0).map((group) => group.length)],
  ["take(-1)", () => naturals().take(-1)],
  ["window(2.5)", () => naturals().window(2.5).map((frame) => frame.length)],
  ["range(0, 10, 0)", () => range(0, 10, 0)],
  ["drop(3)", () => range(0, 5).drop(3)],
];
for (const [title, build] of refusals) {
  try {
    console.log(`${title}: ${list(build().take(3).toArray())}`);
  } catch (error) {
    if (!(error instanceof SeqError)) throw error;
    console.log(`${title}: ${error.name} in ${error.operation}: ${error.message}`);
  }
}
