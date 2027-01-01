// spec: TS-JSON-001(46)
const parse = JSON.parse;
const stringify = JSON.stringify;
const data: unknown = parse('{"ok":true}');
console.log(stringify(data));
// > {"ok":true}
