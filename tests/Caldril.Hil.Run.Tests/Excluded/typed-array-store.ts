// excludes: index outside an array
export {};
const bytes = new Uint8Array(2);
function put(i: number) { return bytes[i] = 7; }
console.log(put(1), put(2), bytes.join());
// > 7 7 0,7
