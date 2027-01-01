function print(value: unknown): void {
    console.log(value);
    console.log(JSON.stringify(value));
}
print({ a: [1, 2], b: "hello", c: undefined });
// > { a: [1, 2], b: "hello", c: undefined }
// > {"a":[1,2],"b":"hello"}
print([true, { x: null }, undefined]);
// > [true, { x: null }, undefined]
// > [true,{"x":null},null]
const token = Symbol("key");
console.log(JSON.stringify({ a: token, b: [token] }));
// > {"b":[null]}
try { console.log(JSON.stringify(12n)); } catch (e) { console.log(e instanceof TypeError); }
// > true
const map: unknown = new Map([["x", 1]]);
console.log(map);
// > Map(1) { "x" => 1 }
const groups: Record<string, string[]> = {};
(groups["a"] ??= []).push("first");
console.log(groups.a.join());
// > first
const match: unknown = "abc".match(/b/);
console.log(Array.isArray(match), Array.isArray(new Uint8Array(1)));
// > true false
