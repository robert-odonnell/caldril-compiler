// Profile §4 Fresh arrays store each value at its destination.
interface Reading { readonly value: number }
class First { value = 3; first = true }
class Second { value = 5; second = true }
const first = new First();
const readings: readonly Reading[] = [first, { value: 4 }];
const rows: readonly [string, readonly string[], Reading][] = [
  ["a", ["low"], first],
  ["b", ["high"], new Second()],
];
first.value = 7;
for (const reading of readings) console.log(reading.value);
for (const [key, labels, reading] of rows) console.log(key + " " + labels.at(0) + " " + reading.value);
