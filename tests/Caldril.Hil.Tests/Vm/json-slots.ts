const storage = new Uint8Array([9, 4, 6]);
const part = storage.subarray(1);
function* numbers() { yield 1; }
console.log(JSON.stringify({ error: new Error("bad"), promise: Promise.resolve(3), part, stream: numbers() }));
// > {"error":{},"promise":{},"part":{"0":4,"1":6},"stream":{}}
