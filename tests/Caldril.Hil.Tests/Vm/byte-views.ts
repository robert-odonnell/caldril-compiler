// spec: INTRINSIC-013(1)
const bytes = new Uint8Array([1, 258, 3, 4]);
const alias = bytes.subarray(1, 3);
const copy = alias.slice();
alias.set([8, 9]);
console.log(bytes.join(), copy.join(), alias.buffer === bytes.buffer, alias.byteOffset);
// > 1,8,9,4 2,3 true 1
const data = new DataView(bytes.buffer);
data.setUint16(1, 0x1234);
console.log(data.getUint16(1, true), bytes.join(), bytes.with(-1, 263).join());
// > 13330 1,18,52,4 1,18,52,7
try { data.getInt32(2); } catch (e) { console.log(e instanceof RangeError); }
// > true
const live = new Uint8Array([1, 2, 3]);
const doubled = live.map((x, i) => { if (!i) live[1] = 5; return x * 2; });
console.log(doubled.join(), live.filter(x => x > 2).join(), live.includes(5));
// > 2,10,6 5,3 true
