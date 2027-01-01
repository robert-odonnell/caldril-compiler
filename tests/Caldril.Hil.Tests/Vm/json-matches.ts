// spec: TS-ARRAY-015(3), TS-REGEXP-010(2)
const match = /(a)|(b)/d.exec("a");
console.log(JSON.stringify({ match, pattern: /a/ }));
if (match) console.log(JSON.stringify(match.indices));
// > {"match":["a","a",null],"pattern":{}}
// > [[0,1],[0,1],null]
