// spec: TS-COLLECTION-001(73)
let s: string | null = "word";
const reset = () => { s = null; };
reset();
const list = [s];
const row = { s, list: [s, "kept"] };
console.log(list, list.length, list[0], row, row.s ?? "missing");
let n: number | undefined = 3;
const clear = () => { n = undefined; };
clear();
const nested = { n, inner: { n } };
console.log(nested, nested.inner.n ?? 4);
let scalar: number | string | undefined = 1;
const change = () => { scalar = "word"; };
change();
const record = { scalar };
console.log(record);
// > [null] 1 null { s: null, list: [null, "kept"] } missing
// > { n: undefined, inner: { n: undefined } } 4
// > { scalar: "word" }
