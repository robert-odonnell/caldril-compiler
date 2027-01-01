function* values() { try { yield 1; yield 2; yield 3 } finally { console.log("closed") } }
const it = values().map(x=>2*x).take(2);
console.log(it.toArray());
console.log(Iterator.from([1,2,3]).filter(x=>x>1).reduce((a,b)=>a+b, 0));
console.log(Object.groupBy([1,2,3], n=>n%2));
console.log(Map.groupBy(["a","bb","c"], x=>x.length).get(1));
// > closed
// > [2, 4]
// > 5
// > { "0": [2], "1": [1, 3] }
// > ["a", "c"]
