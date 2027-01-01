//# console.log of a WeakMap
const cache = new WeakMap<object, number>();
cache.set({}, 1);
console.log(cache);
//= [WeakMap]
