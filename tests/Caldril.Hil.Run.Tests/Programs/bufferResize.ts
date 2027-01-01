// ValidateTypedArray and TypedArrayLength, ECMA-262 23.2 and 10.4.5.
class Samples extends Uint16Array {}
const storage = new ArrayBuffer(8, {maxByteLength: 16});
const samples = new Samples(storage);
const tail = samples.subarray(1);
samples.set([1, 2, 3, 4]);
samples.forEach((sample, index) => {
    if (index === 0) storage.resize(4);
    console.log(index, sample);
});
storage.resize(12);
console.log(samples.length, tail.length, tail instanceof Samples);
const view = new DataView(storage, 2, 2);
storage.resize(1);
console.log(view.byteOffset, view.byteLength);
// > 0 1
// > 1 2
// > 2 undefined
// > 3 undefined
// > 6 5 true
// > 0 0
