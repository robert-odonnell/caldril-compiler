// spec: TS-OBJECT-011(3)
const objects: object[] = [() => 3];
for (const item of objects) console.log("a" in item, "call" in item);
// > false true
