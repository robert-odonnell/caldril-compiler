import { Counter } from "./counter.ts";
import { Deque } from "./deque.ts";
import { BiMap, DefaultMap, MultiMap } from "./maps.ts";
import { OrderedSet } from "./ordered-set.ts";
import { CollectionError, compareNumbers, compareStrings, DuplicateValueError, IndexOutOfRangeError } from "./shared.ts";

const asIs = (text: string): string => text;
const list = (items: readonly string[]): string => (items.length === 0 ? "(none)" : items.join(", "));

/** Runs an action that should be refused and prints the error with the fields it carries. */
function refused(what: string, action: () => void): void {
  try {
    action();
    console.log(`${what}: accepted`);
  } catch (error) {
    if (error instanceof DuplicateValueError) {
      console.log(`${what}: ${error.name}: ${error.message} [${error.value} stays with ${error.heldBy}]`);
    } else if (error instanceof IndexOutOfRangeError) {
      console.log(`${what}: ${error.name}: ${error.message} [index ${error.index}, size ${error.size}]`);
    } else if (error instanceof CollectionError) {
      console.log(`${what}: ${error.name}: ${error.message}`);
    } else {
      throw error;
    }
  }
}

console.log("-- BiMap: badge numbers and students");
const badges = new BiMap<number, string>((badge) => `#${badge}`, asIs);
["Ada", "Ben", "Chidi", "Dana", "Emil", "Farah", "Goro"].forEach((name, index) => badges.set(101 + index, name));
console.log(`${badges.size} badges; #104 is ${badges.get(104) ?? "nobody"}, #110 is ${badges.get(110) ?? "nobody"}; Farah has #${badges.keyOf("Farah") ?? 0}`);
badges.set(102, "Benoit");
console.log(`#102 renamed: Ben has ${badges.keyOf("Ben") === undefined ? "no badge" : "a badge"}, Benoit has #${badges.keyOf("Benoit") ?? 0}; size ${badges.size}`);
refused("give #108 to Ada", () => badges.set(108, "Ada"));
const evicted = badges.force(108, "Ada");
console.log(`forced: Ada has #${badges.keyOf("Ada") ?? 0}, #${evicted ?? 0} is now ${badges.get(101) ?? "unassigned"}; size ${badges.size}`);
console.log(`deleting #103 ${badges.deleteKey(103)}, again ${badges.deleteKey(103)}; Chidi has ${badges.keyOf("Chidi") === undefined ? "no badge" : "a badge"}; consistent ${badges.isConsistent()}`);

console.log("-- MultiMap: enrolments by course");
const requests: readonly [string, string][] = [
  ["algebra", "Ada"], ["biology", "Ada"], ["algebra", "Benoit"], ["drama", "Chidi"], ["biology", "Chidi"], ["algebra", "Dana"],
  ["chemistry", "Dana"], ["biology", "Dana"], ["algebra", "Ada"], ["chemistry", "Emil"], ["drama", "Farah"], ["algebra", "Goro"],
  ["biology", "Goro"], ["chemistry", "Goro"], ["drama", "Goro"], ["biology", "Chidi"],
];
const enrolments = new MultiMap<string, string>();
const repeats = requests.filter(([course, student]) => !enrolments.add(course, student));
console.log(`${requests.length} requests: ${enrolments.size} enrolments in ${enrolments.keyCount} courses, repeats ${list(repeats.map(([c, s]) => `${s}/${c}`))}`);
for (const course of enrolments.keys()) {
  console.log(`  ${course.padEnd(9)} ${enrolments.get(course).length}: ${list(enrolments.get(course))}`);
}
const timetable = enrolments.invert();
console.log(`by student: Goro takes ${list(timetable.get("Goro"))}; Emil takes ${list(timetable.get("Emil"))}; Hana takes ${list(timetable.get("Hana"))}`);

const dropped = `${timetable.remove("Goro", "drama")}, again ${timetable.remove("Goro", "drama")}, still listed ${timetable.has("Goro", "drama")}`;
const released = list(timetable.removeAll("Emil"));
console.log(`in that view Goro drops drama: ${dropped}; Emil leaves, releasing ${released}`);
console.log(`  ${timetable.size} pairs for ${timetable.keyCount} students, consistent ${timetable.isConsistent()}; the course view still has ${enrolments.size}, consistent ${enrolments.isConsistent()}`);

console.log("-- Counter: courses per student");
const load = new Counter<string>(asIs);
enrolments.forEach((_course, student) => load.add(student));
const ranked = (counter: Counter<string>, limit?: number): string => list(counter.mostCommon(limit).map(([item, count]) => `${item} ${count}`));
console.log(`${load.total} counted for ${load.distinct} students; top 3: ${ranked(load, 3)}; Hana ${load.count("Hana")}`);
const evening = new Counter<string>(asIs, ["Emil", "Hana", "Emil", "Ada", "Emil"]);
load.absorb(evening);
console.log(`with ${evening.total} evening classes: ${ranked(load)} (total ${load.total})`);
console.log(`Emil drops 3: ${load.remove("Emil", 3)} left; Hana drops 1: ${load.remove("Hana")} left, so she is forgotten: ${load.distinct} students, total ${load.total}`);
refused("Benoit drops 2", () => load.remove("Benoit", 2));
refused("add Ada 0 times", () => load.add("Ada", 0));

console.log("-- DefaultMap of OrderedSet: rosters");
const rosters = new DefaultMap<string, OrderedSet<string>>(() => new OrderedSet<string>(compareStrings));
enrolments.forEach((course, student) => rosters.get(course).add(student));
const algebra = rosters.get("algebra");
const biology = rosters.get("biology");
const drama = rosters.get("drama");
console.log(`algebra ${list(algebra.toArray())} | biology ${list(biology.toArray())} | drama ${list(drama.toArray())}`);
console.log(`algebra or biology: ${list(algebra.union(biology).toArray())}`);
console.log(`both: ${list(algebra.intersection(biology).toArray())}; algebra only: ${list(algebra.difference(biology).toArray())}; biology only: ${list(biology.difference(algebra).toArray())}`);
const everyone = algebra.union(biology).union(drama).union(rosters.get("chemistry"));
console.log(`drama within biology: ${drama.isSubsetOf(biology)}; drama within everyone (${everyone.size}): ${drama.isSubsetOf(everyone)}; sorted ${everyone.isConsistent()}`);
console.log(`first ${everyone.min()}, last ${everyone.max()}, third ${everyone.at(2)}; Emil is at ${everyone.rank("Emil")}, Hana would be at ${everyone.rank("Hana")}`);
const before = `${rosters.size} rosters made by ${rosters.created} factory calls`;
console.log(`${before}; peek zoology: ${rosters.peek("zoology") === undefined ? "nothing" : "a roster"}, size still ${rosters.size}; get zoology: ${rosters.get("zoology").size} members, size ${rosters.size}`);
const marks = new OrderedSet<number>(compareNumbers, [72, 55, 91, 72, 64, 88, 55]);
console.log(`7 marks, ${marks.size} distinct: ${marks.toArray().join(" ")}; delete 64 ${marks.delete(64)}, delete 65 ${marks.delete(65)}, has 88 ${marks.has(88)}, lowest ${marks.min()}`);
refused("fifth mark", () => { marks.at(4); });
refused("largest of nothing", () => { new OrderedSet<number>(compareNumbers).max(); });

console.log("-- Deque: a waiting list in a ring of 4");
const waiting = new Deque<string>(4);
const state = (): string => `${waiting.size}/${waiting.capacity} front ${(waiting.peekFront() ?? "-").padEnd(5)} back ${(waiting.peekBack() ?? "-").padEnd(5)} ${waiting.layout(asIs)}`;
const steps: readonly [string, () => string][] = [
  ["Ada, Ben, Chidi join", () => { ["Ada", "Ben", "Chidi"].forEach((name) => waiting.pushBack(name)); return ""; }],
  ["two are seated", () => `${waiting.popFront()}, ${waiting.popFront()}`],
  ["Dana, Emil join (wraps)", () => { waiting.pushBack("Dana"); waiting.pushBack("Emil"); return ""; }],
  ["Farah jumps the queue", () => { waiting.pushFront("Farah"); return ""; }],
  ["Goro joins (grows)", () => { waiting.pushBack("Goro"); return ""; }],
  ["the last one leaves", () => waiting.popBack()],
  ["Hana jumps (wraps back)", () => { waiting.pushFront("Hana"); return ""; }],
];
for (const [what, action] of steps) {
  const result = action();
  console.log(`${what.padEnd(24)}${(result === "" ? "" : `-> ${result}`).padEnd(12)}${state()}`);
}
console.log(`in order: ${list(waiting.toArray())}`);
const seated: string[] = [];
while (waiting.size > 0) {
  seated.push(waiting.popFront());
}
console.log(`all seated: ${list(seated)}; ${state()}`);
refused("seat one more", () => { waiting.popFront(); });
refused("a deque of 0", () => { new Deque<number>(0); });
