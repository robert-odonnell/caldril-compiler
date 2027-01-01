// spec: INTRINSIC-013(1,3). Convert to an index before checking the extent.
function size(n: number) {
    try { return new Uint8Array(n).length; }
    catch (e) { return e instanceof RangeError ? -1 : -2; }
}
console.log(size(NaN), size(2.9), size(-0.9), size(-1), size(Infinity), size(9007199254740992));
// > 0 2 0 -1 -1 -1
const bytes = new Uint8Array(4);
const view = new DataView(bytes.buffer);
view.setUint16(0, 0x1234);
function read(n: number) {
    try { return view.getUint16(n); }
    catch (e) { return e instanceof RangeError ? -1 : -2; }
}
console.log(read(NaN), read(0.9), read(-1), read(3), read(Infinity));
// > 4660 4660 -1 -1 -1
function storage(values: number[]) {
    const buffer = new Uint8Array(4 * values.length).buffer;
    return new DataView(buffer, 0).byteLength;
}
console.log(storage([]), storage([1, 2, 3]));
// > 0 12
