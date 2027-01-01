// excludes: shared memory and atomic operations
console.log(Atomics.load(new Int32Array(1), 0));
// > 0
