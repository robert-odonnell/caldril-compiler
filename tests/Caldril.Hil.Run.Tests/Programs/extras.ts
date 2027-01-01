const a = new Set([1,2,3]), b = new Set([3,2,4])
console.log([...a.union(b)], [...a.intersection(b)], [...a.difference(b)], [...a.symmetricDifference(b)])
console.log(a.isSubsetOf(b),a.isSupersetOf(new Set([2])),a.isDisjointFrom(new Set([5])))
// 24.2.4 intersection follows the smaller set's order.
console.log([...a.intersection(new Map([[3,1],[1,1]]))])
// > [1, 2, 3, 4] [2, 3] [1] [1, 4]
// > false true true
// > [3, 1]
const t = new Float64Array([NaN,10,2,0,-0])
console.log([...t.toSorted()], [...t.sort()])
let obj:any = {data:t,more:t.buffer}
obj.back = obj
let copy = structuredClone(obj,{transfer:[t.buffer]})
console.log(copy.back === copy,copy.data.buffer === copy.more,t.length,copy.data.length)
try { structuredClone(()=>1) } catch(e:any){console.log(e.name)}
// > [-0, 0, 2, 10, NaN] [-0, 0, 2, 10, NaN]
// > true true 0 5
// > DataCloneError
const r = new FinalizationRegistry(()=>{})
r.register(obj, 1, copy)
console.log(r.unregister(copy), r.unregister(copy), new WeakRef(obj).deref() === obj)
console.log(Object.prototype.toString.call(a.keys()),Array.prototype[Symbol.unscopables].map,Array.prototype[Symbol.unscopables].at)
// > true false true
// > [object Set Iterator] undefined true
