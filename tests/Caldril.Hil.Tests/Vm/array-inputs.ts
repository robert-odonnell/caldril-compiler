// spec: TS-BYTES-006(3)
function read(view: Int8Array | Uint16Array, i: number): number { return view[i] ?? 99; }
console.log(read(new Int8Array([255]), 0), read(new Uint16Array([256]), 0), read(new Int8Array(), 0));
// > -1 256 99

// spec: TS-LIBRARY-001(19)
interface Values { [Symbol.iterator](): Iterator<string>; }
function collect(values: Values) {
    return Array.from(values).join() + ":" + Array.from(values, (s, i) => s + i).join();
}
console.log(collect(["a", "b"]), collect(new Set(["q"])));
// > a,b:a0,b1 q:q0
