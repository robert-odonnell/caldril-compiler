import { ArgumentError, chunk, groupBy, partition, scan, sumBy, uniqueBy, unzip, zip } from "./arrays.ts";
import { compose, curry2, curry3, identity, Lazy, memoize, pipe } from "./functions.ts";
import type { Memo } from "./functions.ts";
import { flatMapMaybe, foldEither, foldMaybe, fromOptional, getEitherOrElse, getMaybeOrElse, mapEither, mapMaybe, none, separate, some } from "./option.ts";
import type { Maybe } from "./option.ts";
import { comparing } from "./ordering.ts";
import { parseEmployee, ROWS } from "./staff.ts";
import type { Employee } from "./staff.ts";

const names = (people: readonly Employee[]): string => people.map((person) => person.name).join(", ");

console.log("-- validation through Either");
const parsed = ROWS.map((row, index) => parseEmployee(row, index + 1));
const [rejections, staff] = separate(parsed);
console.log(`${ROWS.length} rows: ${staff.length} accepted, ${rejections.length} rejected`);
for (const rejection of rejections) {
  console.log(`  line ${String(rejection.line).padStart(2)}: ${rejection.field} ${rejection.reason}`);
}
const verdicts = [parsed[0], parsed[6]].map((row) => foldEither(row, (bad) => `rejected for its ${bad.field}`, (good) => `${good.name} of ${good.team}`));
const salaries = [parsed[1], parsed[10]].map((row) => getEitherOrElse(mapEither(row, (person) => person.salary), 0));
console.log(`fold: line 1 is ${verdicts[0]}, line 7 is ${verdicts[1]}`);
console.log(`salary or else 0: line 2 gives ${salaries[0]}, line 11 gives ${salaries[1]}`);

console.log("-- grouped totals");
const payroll = sumBy(staff, (person) => person.salary);
const teams = groupBy(staff, (person) => person.team);
let acrossTeams = 0;
for (const [team, members] of teams) {
  const total = sumBy(members, (person) => person.salary);
  acrossTeams += total;
  console.log(`${team.padEnd(9)}${members.length} people, payroll ${total}, average ${(total / members.length).toFixed(2)}`);
}
console.log(`${teams.size} teams, ${staff.length} people, payroll ${payroll}; the team totals add up to ${acrossTeams}`);

console.log("-- sorted: by team, best paid first, ties by name");
const byPayDescending = comparing((person: Employee) => person.salary).reversed();
const listing = comparing((person: Employee) => person.team).then(byPayDescending).thenBy((person) => person.name);
const listed = listing.sort(staff);
for (const [team, members] of groupBy(listed, (person) => person.team)) {
  console.log(`${team.padEnd(9)}${members.map((person) => `${person.name} ${person.salary}`).join(", ")}`);
}
const bySeniority = comparing((person: Employee) => person.joined).thenBy((person) => person.id);
const seniority = bySeniority.sort(staff);
console.log(`longest serving: ${names(seniority.slice(0, 3))}; newest: ${names(bySeniority.reversed().sort(staff).slice(0, 3))}`);
console.log(`input sorted by that listing: ${listing.isSorted(staff)}; output: ${listing.isSorted(listed)}; reversed output: ${listing.reversed().isSorted(listed)}`);

console.log("-- combinators");
const [veterans, recent] = partition(staff, (person) => person.joined < 2020);
console.log(`partition: ${veterans.length} joined before 2020 (${names(veterans)}), ${recent.length} since`);
const running = scan(seniority, 0, (sum, person) => sum + person.salary);
console.log(`scan, payroll as people joined: ${running.join(" ")}`);
const firstNames = seniority.map((person) => person.name.split(" ")[0]);
const pairs = zip(firstNames, running);
const [unzippedNames, unzippedTotals] = unzip(pairs);
const restored = unzippedNames.join() === firstNames.join() && unzippedTotals.join() === running.join();
console.log(`zip: ${pairs.slice(0, 4).map(([name, sum]) => `${name}=${sum}`).join(" ")} ... (${pairs.length} pairs); unzip restores both: ${restored}`);
const firstHires = uniqueBy(seniority, (person) => person.team);
console.log(`uniqueBy, first hire per team: ${firstHires.map((person) => `${person.team} ${person.joined} ${person.name}`).join("; ")}`);
const groups = chunk(firstNames, 4);
console.log(`chunk by 4: ${groups.map((group) => group.join("+")).join(" | ")}`);
try {
  chunk(firstNames, 0);
} catch (error) {
  if (!(error instanceof ArgumentError)) {
    throw error;
  }
  console.log(`chunk by 0: ${error.name} (${error.argument}): ${error.message}`);
}

console.log("-- Maybe: who manages whom");
const byId = new Map(staff.map((person): [number, Employee] => [person.id, person]));
const find = (id: number): Maybe<Employee> => fromOptional(byId.get(id));
const managerOf = (person: Employee): Maybe<Employee> => flatMapMaybe(fromOptional(person.managerId), find);
for (const id of [3, 8, 1, 7]) {
  const person = find(id);
  const manager = flatMapMaybe(person, managerOf);
  const above = flatMapMaybe(manager, managerOf);
  const who = getMaybeOrElse(mapMaybe(person, (found) => found.name), `nobody with id ${id}`);
  const chain = foldMaybe(manager, () => "reports to nobody", (boss) => `reports to ${boss.name}`);
  console.log(`${who} ${chain}, and above that ${getMaybeOrElse(mapMaybe(above, (boss) => boss.name), "nobody")}`);
}

console.log("-- memoize");
const depth: Memo<number, number> = memoize((id: number) => foldMaybe(flatMapMaybe(find(id), managerOf), () => 0, (boss) => 1 + depth.get(boss.id)));
const depths = staff.map((person) => `${person.id}:${depth.get(person.id)}`).join(" ");
console.log(`levels below the top, by id: ${depths} (${depth.misses} computed, ${depth.hits} reused)`);
console.log(`asked again: ${staff.map((person) => depth.get(person.id)).join("")} (${depth.misses} computed, ${depth.hits} reused)`);
const fib: Memo<number, number> = memoize((n: number) => (n < 2 ? n : fib.get(n - 1) + fib.get(n - 2)));
console.log(`fib(60) = ${fib.get(60)} with ${fib.misses} computed and ${fib.hits} reused; unmemoized it takes ${2 * fib.get(61) - 1} calls`);

console.log("-- Lazy");
let evaluations = 0;
const summary = new Lazy(() => {
  evaluations += 1;
  return `${staff.length} people cost ${payroll * 12} a year`;
});
const headline = summary.map((text) => text.toUpperCase());
console.log(`before reading: evaluated ${summary.evaluated}, mapped ${headline.evaluated}, thunk ran ${evaluations} times`);
console.log(`${headline.value} / ${summary.value}`);
console.log(`after reading both, the mapped one twice: thunk ran ${evaluations} time, evaluated ${summary.evaluated}, ${headline.value.length} characters`);

console.log("-- laws, checked on samples");
const samples = [-7, -1, 0, 1, 2, 9, 40, 1001];
const law = (name: string, holds: (x: number) => boolean): void => {
  const failures = samples.filter((x) => !holds(x));
  console.log(`${name}: ${failures.length === 0 ? `holds on ${samples.length} samples` : `FAILS for ${failures.join(", ")}`}`);
};
const unchanged = (x: number): number => identity(x);
const add3 = (x: number): number => x + 3;
const double = (x: number): number => x * 2;
const show = (x: number): string => `<${x}>`;
const size = (text: string): number => text.length;
const evenOnly = (x: number): Maybe<number> => (x % 2 === 0 ? some(x / 2) : none());
const same = (a: Maybe<number>, b: Maybe<number>): boolean => (a.kind === "some" && b.kind === "some" ? a.value === b.value : a.kind === b.kind);
const volume = (a: number, b: number, c: number): number => a * b * c;
law("pipe is associative", (x) => pipe(pipe(add3, double), show)(x) === pipe(add3, pipe(double, show))(x) && pipe(add3, double, show)(x) === pipe(add3, pipe(double, show))(x));
law("compose is pipe backwards", (x) => compose(show, double, add3)(x) === pipe(add3, double, show)(x) && compose(size, show, double, add3)(x) === pipe(add3, double, show, size)(x));
law("identity is neutral", (x) => pipe(unchanged, show)(x) === show(x) && compose(show, unchanged)(x) === show(x));
law("map identity", (x) => same(mapMaybe(evenOnly(x), unchanged), evenOnly(x)) && [x, x + 1].map(unchanged).join() === [x, x + 1].join());
law("map composition", (x) => same(mapMaybe(mapMaybe(evenOnly(x), add3), double), mapMaybe(evenOnly(x), pipe(add3, double))));
law("flatMap identities", (x) => same(flatMapMaybe(some(x), evenOnly), evenOnly(x)) && same(flatMapMaybe(evenOnly(x), (v) => some(v)), evenOnly(x)));
law("curried equals uncurried", (x) => curry3(volume)(x)(3)(5) === volume(x, 3, 5) && curry2((a: number, b: string) => `${a}${b}`)(x)("!") === `${x}!`);
law("chunks concatenate back", (x) => chunk(samples, Math.abs(x) + 1).flat().join() === samples.join());
