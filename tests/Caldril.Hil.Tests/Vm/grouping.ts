// spec: TS-COLLECTION-002(3), TS-RECORD-004(1), INTRINSIC-STRING-024(1)
const readings = [9, 2];
const buckets = Map.groupBy(readings, (item, i) => {
    if (i === 0) { readings.push(5); readings[0] = 4; }
    return item % 2;
});
for (const [key, values] of buckets) console.log(key, values.join());
const words = ["toString", "__proto__", "toString"];
const byName = Object.groupBy(words, name => name);
console.log(Object.keys(byName).join(), Object.values(byName).map(group => group?.length).join());
console.log([21, 3, 1, -2].sort().join());
// > 1 9,5
// > 0 2
// > toString,__proto__ 2,1
// > -2,1,21,3
export {};
