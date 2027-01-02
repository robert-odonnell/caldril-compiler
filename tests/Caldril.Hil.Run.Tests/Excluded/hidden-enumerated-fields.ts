// excludes: copying what the type does not show
export {};
// spec: CMP-HIL-006(47)
interface Shown { p: number }
const original = { p: 1, hidden: 2, "3": 3 };
const shown: Shown = original;
const values = Object.values(shown);
original.p = 4;
console.log(values.join(), Object.entries(shown).length, Object.values(shown).join());
// > 3,1,2 3 3,4,2
