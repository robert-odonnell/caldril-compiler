// spec: TS-ITERATION-001(40)
const map = new Map([["one", 1], ["two", 2]]);
function change() { map.delete("one"); return "then"; }
const keys = [...map.keys(), change(), ...map.keys()];
console.log(keys.join(), [...map.values()].join());
const set = new Set([3, 4]);
const joined = [...set, ...set.values()];
joined[0] = 0;
console.log(joined.join(), [...set].join());
// > one,two,then,two 2
// > 0,4,3,4 3,4
