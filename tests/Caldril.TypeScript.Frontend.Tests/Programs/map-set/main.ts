interface Student {
  name: string;
  grade: number;
  courses: string[];
}

const students: Student[] = [
  { name: "Ana", grade: 10, courses: ["math", "physics", "art"] },
  { name: "Ben", grade: 11, courses: ["math", "history"] },
  { name: "Cleo", grade: 10, courses: ["biology", "art"] },
  { name: "Dev", grade: 12, courses: ["math", "physics", "chemistry"] },
  { name: "Eli", grade: 11, courses: ["history", "art", "music"] },
  { name: "Fay", grade: 12, courses: ["physics", "music"] },
];

function groupBy<T, K>(items: T[], key: (item: T) => K): Map<K, T[]> {
  const groups = new Map<K, T[]>();
  for (const item of items) {
    const k = key(item);
    const group = groups.get(k);
    if (group === undefined) {
      groups.set(k, [item]);
    } else {
      group.push(item);
    }
  }
  return groups;
}

const byGrade = groupBy(students, (s) => s.grade);
for (const [grade, members] of byGrade) {
  console.log(`grade ${grade}: ${members.map((s) => s.name).join(", ")}`);
}

const enrolment = new Map<string, Set<string>>();
for (const student of students) {
  for (const course of student.courses) {
    if (!enrolment.has(course)) {
      enrolment.set(course, new Set());
    }
    enrolment.get(course)!.add(student.name);
  }
}
const courseNames = [...enrolment.keys()].sort();
for (const course of courseNames) {
  const names = enrolment.get(course)!;
  console.log(`${course.padEnd(10)} ${names.size} ${[...names].join(" ")}`);
}

function union<T>(a: Set<T>, b: Set<T>): Set<T> {
  return new Set([...a, ...b]);
}
function intersection<T>(a: Set<T>, b: Set<T>): Set<T> {
  return new Set([...a].filter((x) => b.has(x)));
}
function difference<T>(a: Set<T>, b: Set<T>): Set<T> {
  const out = new Set<T>();
  a.forEach((x) => {
    if (!b.has(x)) {
      out.add(x);
    }
  });
  return out;
}

const math = enrolment.get("math")!;
const physics = enrolment.get("physics")!;
console.log(`math or physics: ${[...union(math, physics)].join(", ")}`);
console.log(`math and physics: ${[...intersection(math, physics)].join(", ")}`);
console.log(`math not physics: ${[...difference(math, physics)].join(", ")}`);

const allCourses = new Set(students.flatMap((s) => s.courses));
console.log(`${allCourses.size} distinct courses, has music: ${allCourses.has("music")}, has latin: ${allCourses.has("latin")}`);

const letters = new Set("mississippi");
console.log(`letters of mississippi: ${[...letters].join("")} (${letters.size})`);

const counts = new Map<string, number>();
for (const ch of "mississippi") {
  counts.set(ch, (counts.get(ch) ?? 0) + 1);
}
const ranked = [...counts.entries()].sort((a, b) => b[1] - a[1]);
console.log(`letter counts: ${ranked.map(([ch, n]) => `${ch}:${n}`).join(" ")}`);

const documents = new Map<number, string>([
  [1, "the cat sat on the mat"],
  [2, "the dog chased the cat"],
  [3, "a bird sat on a branch"],
]);
const index = new Map<string, Set<number>>();
documents.forEach((text, id) => {
  for (const word of text.split(" ")) {
    const ids = index.get(word) ?? new Set<number>();
    ids.add(id);
    index.set(word, ids);
  }
});
function search(...words: string[]): number[] {
  let result: Set<number> | null = null;
  for (const word of words) {
    const ids = index.get(word) ?? new Set<number>();
    result = result === null ? new Set(ids) : intersection(result, ids);
  }
  return result === null ? [] : [...result].sort((a, b) => a - b);
}
console.log(`index has ${index.size} words`);
for (const query of [["cat"], ["sat", "on"], ["the", "cat"], ["dog", "bird"], ["fish"]]) {
  console.log(`search ${query.join("+")}: [${search(...query).join(", ")}]`);
}

const cache = new Map<string, number>();
cache.set("a", 1).set("b", 2).set("c", 3);
cache.delete("b");
cache.set("b", 20);
cache.set("a", 10);
console.log(`insertion order kept: ${[...cache].map(([k, v]) => k + "=" + v).join(", ")}`);
const visited: string[] = [];
for (const key of cache.keys()) {
  visited.push(key);
  if (key === "a") {
    cache.set("d", 4);
    cache.delete("c");
  }
}
console.log(`visited while mutating: ${visited.join(",")} size ${cache.size}`);
const nan = new Set([NaN, NaN, 0, -0, 1]);
console.log(`NaN is one key: ${nan.size} values, has NaN ${nan.has(NaN)}`);
cache.clear();
console.log(`after clear: ${cache.size}`);
