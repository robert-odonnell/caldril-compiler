import { between, from, has, max, oneOf, Query, sum } from "./query";

interface Employee { id: number; name: string; team: string; salary: number; started: Date; manager: number | null }
const day = (text: string) => new Date(`${text}T00:00:00Z`);
const staff: Employee[] = [
  { id: 1, name: "Ada", team: "core", salary: 90, started: day("2019-02-01"), manager: null },
  { id: 2, name: "Bo", team: "core", salary: 70, started: day("2021-06-15"), manager: 1 },
  { id: 3, name: "Cy", team: "web", salary: 65, started: day("2020-01-10"), manager: 1 },
  { id: 4, name: "Di", team: "web", salary: 80, started: day("2018-09-01"), manager: 3 },
  { id: 5, name: "Ed", team: "ops", salary: 55, started: day("2022-03-03"), manager: null },
];
const teams = [{ code: "core", floor: 3 }, { code: "web", floor: 1 }, { code: "ops", floor: 0 }, { code: "ops", floor: 9 }];

const names = (query: Query<Employee>) => query.select((e) => e.name).toArray().join(" ");
console.log(names(from(staff).where((e) => e.team === "core")));
const inRange = has((e: Employee) => e.salary, between(65, 90));
console.log(names(from(staff).where((e) => inRange(e)).where((e) => e.name !== "Bo")));
const inTeam = has((e: Employee) => e.team, oneOf("ops", "web"));
console.log(names(from(staff).where((e) => inTeam(e)).where((e) => e.manager !== null)));
const early = (e: Employee): boolean => e.started.getTime() < day("2020-01-01").getTime() && /^[A-D]/.test(e.name);
console.log(names(from(staff).where(early).orderBy((e) => e.started.getTime())));
console.log(names(from(staff).orderBy((e) => e.salary, "desc")), "/", names(from(staff).orderBy((e) => e.manager)));

console.log(from(staff).pick((e) => (e.manager === null ? undefined : e.manager * 10)).distinct().toArray().join());
for (const row of from(staff).select(({ name, salary }) => ({ name, salary })).skip(3)) console.log(row.name, row.salary);

const summary = from(staff)
  .groupBy((e) => e.team)
  .select(({ key, items }) => ({
    team: key,
    people: items.length,
    cost: sum((e: Employee) => e.salary)(items),
    top: max((e: Employee) => e.salary)(items),
  }))
  .orderBy((s) => s.cost, "desc");
for (const { team, people, cost, top } of summary) console.log(`${team.padEnd(5)}${people}${String(cost).padStart(5)}${top.toFixed(1).padStart(7)}`);

const placed = from(staff).join(teams, (e) => e.team, (t) => t.code, (e, t) => `${e.name}@${t.floor}`);
console.log(placed.toArray().join(" "));

let read = 0;
const watched = Query.range(1).select((n) => (read++, n * n)).where((n) => n % 3 === 1);
console.log(read, watched.take(3).toArray().join(), read);
console.log(watched.first(), read, Query.range(0, 10, 4).toArray().join(), Query.range(5, 5).first() ?? "none");

const byId = from(staff).toMap((e) => e.id);
function employee(id: number): Employee {
  const found = byId.get(id);
  if (found === undefined) throw new Error("Unknown employee");
  return found;
}
const chain = (e: Employee): string => (e.manager === null ? e.name : `${e.name} < ${chain(employee(e.manager))}`);
console.log(chain(employee(4)), byId.size);

const letters = from("hello world").where((c) => c !== " ").groupBy((c) => c).where((g) => g.items.length > 1);
console.log(letters.select((g) => `${g.key}${g.items.length}`).toArray().join(" "), letters.count());
staff.push({ id: 6, name: "Flo", team: "ops", salary: 100, started: day("2023-01-01"), manager: 5 });
console.log(summary.first()?.team, summary.count());
