// ECMA-262 25.2.5, SharedArrayBuffer.prototype.grow.
let bytes = new SharedArrayBuffer(4, { maxByteLength: 12 });
let track = new Uint8Array(bytes), fixed = new Uint8Array(bytes, 0, 4);
track[1] = 9;
bytes.grow(8);
console.log(track.length, fixed.length, fixed[1], track[6]);
try { bytes.grow(4); } catch (error) { console.log(error.name); }
// > 8 4 9 0
// > RangeError
