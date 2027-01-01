// ECMA-262 25.4, atomic read-modify-write and asynchronous wakeup.
const view = new Int32Array(new SharedArrayBuffer(8));
console.log(Atomics.exchange(view, 1, 8), Atomics.add(view, 1, 5));
const waiting = Atomics.waitAsync(view, 1, 13);
waiting.value.then(status => console.log(status));
console.log(waiting.async, Atomics.notify(view, 1), Atomics.load(view, 1));
// > 0 8
// > true 1 13
// > ok
