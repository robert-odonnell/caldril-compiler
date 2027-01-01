const a = [2, 3];
const other = a;
a[a.length] = 4;
other[1] += 3;
a.push(5);
const pair: [string, number] = ["item", a[1]];
console.log(pair[0], pair[1], other.length, a.slice(1).join("-"));
// > item 6 4 6-4-5
const slots = new Array<number>(3).fill(6);
console.log(slots.join());
// > 6,6,6
