// spec: TS-ITERATION-001(40)
const map = new Map<string, number>();
map.set("a", 1);
map.set("b", 2);
for (const [k, v] of map.entries()) {
    console.log(k, v);
    if (k === "a") { map.delete("b"); map.set("c", 3); }
}
// > a 1
// > c 3
const saved: [string, number][] = [];
for (const pair of map) saved.push(pair);
map.set("a", 5);
console.log(saved[0][1], saved[0] === saved[1]);
// > 1 false
for (const [x, y] of new Set([4]).entries()) console.log(x + y);
// > 8
for await (const value of map.values()) console.log(value);
// > 5
// > 3
export {};
console.log(new Set(new Uint8Array([1, 1, 2])).size, new Map(map).get("a"));
// > 2 5
function* values() { yield 1; yield 2; yield 1; }
console.log(new Set(values()).size);
// > 2
