function steps(start: number) {
    const calls: (() => number)[] = [];
    let n = start;
    for (let i = 0; i < 3; i++) calls.push(() => n++ + i);
    return calls;
}
const all = steps(10);
console.log(all.map(f => f()).join(","), all[0]());
// > 10,12,14 13
const readers: (() => number)[] = [];
for (let n = 0, original = () => n; n < 3; n++) {
    ++n;
    readers.push(original, () => n);
}
console.log(readers.map(f => f()).join());
// > 0,1,0,3
