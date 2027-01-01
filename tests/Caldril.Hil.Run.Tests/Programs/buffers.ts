// DataView defaults to big endian. A subarray shares the original buffer.
const a = new Uint8Array([255, 256, 257, -1]);
const b = a.subarray(1,3);
const d = new DataView(a.buffer);
console.log([...a], d.getUint16(0), a.byteLength, b.byteOffset);
d.setUint16(1,0x1234);
console.log([...b], d.getUint16(1,true), ArrayBuffer.isView(b));
a.set(b, 0);
console.log([...a], a[10], 0 in a);
try { d.getUint32(2) } catch(e:any) { console.log(e.name) }
// > [255, 0, 1, 255] 65280 4 1
// > [18, 52] 13330 true
// > [18, 52, 52, 255] undefined true
// > RangeError
