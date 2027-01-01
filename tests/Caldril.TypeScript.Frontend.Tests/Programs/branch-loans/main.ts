import { Library, type Catalogued } from "./library.ts";

interface Score extends Catalogued {
  composer: string;
}

const shelf = new Library<Score>();
const catalogue: Score[] = [
  { code: "S1", title: "Trio", composer: "Bell" },
  { code: "S2", title: "Night music", composer: "Lake" },
  { code: "S3", title: "Five songs", composer: "Lake" },
];
for (const score of catalogue) {
  shelf.add(score);
  console.log(`${score.code}: ${score.composer}, ${score.title}`);
}

console.log(shelf.lend("S2", "Jo", 7));
console.log(shelf.lend("S1", "Sam", 9));
console.log(shelf.lend("S2", "Sam", 10));
console.log(shelf.lend("S4", "Ari", 11));
console.log(`renew as Sam: ${shelf.renew("S2", "Sam", 3)}`);
console.log(`renew as Jo: ${shelf.renew("S2", "Jo", 3)}`);
for (const day of [9, 10, 12]) {
  const overdue = shelf.overdue(day);
  console.log(`day ${day}, overdue ${overdue.length}`);
  for (const notice of overdue) console.log(`  ${notice}`);
}
console.log(`returned S1: ${shelf.checkIn("S1")}`);
console.log(`returned again: ${shelf.checkIn("S1")}`);
console.log(shelf.lend("S1", "Ari", 20));
