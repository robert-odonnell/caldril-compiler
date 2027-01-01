import { LinkedList } from "./list.ts";

const numbers = LinkedList.from([5, 3, 8, 1, 9, 2]);
console.log(`numbers: ${numbers.toString()} (size ${numbers.size})`);

numbers.prepend(0);
numbers.append(10);
console.log(`after prepend/append: ${numbers.toString()}`);

console.log(`index of 8: ${numbers.indexOf(8)}, index of 42: ${numbers.indexOf(42)}`);
console.log(`element 3: ${numbers.get(3)}, element 99: ${numbers.get(99)}`);
console.log(`first above 6: ${numbers.find((n) => n > 6)}`);

const squares = numbers.map((n) => n * n);
console.log(`squares: ${squares.toString()}`);
console.log(`sum of squares: ${squares.reduce((acc, n) => acc + n, 0)}`);

const evens = numbers.filter((n) => n % 2 === 0);
console.log(`evens: ${evens.toString()}`);

numbers.reverse();
console.log(`reversed: ${numbers.toString()}`);

const removed = numbers.remove((n) => n < 3);
console.log(`removed ${removed} below 3: ${numbers.toString()} (size ${numbers.size})`);
numbers.append(11);
console.log(`append after remove: ${numbers.toString()}`);

const queue = new LinkedList<string>();
for (const word of ["alpha", "beta", "gamma"]) {
  queue.append(word);
}
let item = queue.removeFirst();
while (item !== undefined) {
  console.log(`dequeued ${item}, ${queue.size} left`);
  item = queue.removeFirst();
}
console.log(`queue now: ${queue.toString()}, empty: ${queue.isEmpty()}`);

interface Person {
  name: string;
  age: number;
}
const people = LinkedList.from<Person>([
  { name: "Ann", age: 31 },
  { name: "Bob", age: 17 },
  { name: "Cid", age: 45 },
]);
const adults = people.filter((p) => p.age >= 18).map((p) => `${p.name} (${p.age})`);
console.log(`adults: ${adults.toString()}`);
people.forEach((p, i) => console.log(`  ${i}: ${p.name}`));
