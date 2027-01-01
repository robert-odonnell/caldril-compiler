function deep(): any { return [1].map(deep) }
try { deep() } catch (e: any) { console.log(e.name) }
// > RangeError
function rec(n: number): number { return n === 0 ? 0 : 1 + rec(n - 1) }
console.log(rec(9000))
// > 9000
