// spec: TS-JSON-001(46)
const parse = JSON.parse;
const encode = JSON.stringify;
let root: unknown;
const data: unknown = parse('{"b":3,"items":[1.20,true],"0":0,"b":1e+3}',
    function (this: unknown, key: string, value: unknown, context: { source?: string }) {
        console.log(key, context.source, Array.isArray(this));
        if (key === "items" && Array.isArray(value)) console.log(value.length, Object.keys(value), 1 in value);
        if (key === "") root = this;
        return key === "b" || key === "1" ? undefined : value;
    });
console.log(encode(data), encode(root));
const box = { toJSON(key: string) { console.log("toJSON", key); return 4; } };
const obj = { x: box, values: [1, 2], hidden: 5 };
console.log(encode(obj, function (this: unknown, key: string, value: unknown) {
    console.log("replace", key, this === obj);
    if (key === "hidden" || key === "0") return undefined;
    return typeof value === "number" ? value + 1 : value;
}));
// > 0 0 false
// > b 1e+3 false
// > 0 1.20 true
// > 1 true true
// > items undefined false
// > 2 ["0"] false
// >  undefined false
// > {"0":0,"items":[1.2,null]} {"":{"0":0,"items":[1.2,null]}}
// > replace  false
// > toJSON x
// > replace x true
// > replace values true
// > replace 0 false
// > replace 1 false
// > replace hidden true
// > {"x":5,"values":[null,3]}
