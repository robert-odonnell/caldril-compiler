// Text is counted, cut and searched by UTF-16 units, as JavaScript does it. A cut can leave half of a pair, which is a text of its own.
const cat = "🐱";
const text = "a🐱é中🐱b";
console.log(text.length, cat.length, "".length);
console.log(text.charCodeAt(1), text.charCodeAt(2), text.codePointAt(1), text.codePointAt(2), text.charCodeAt(99));
console.log(text.slice(1, 3) === cat, text.slice(1, 2) === cat, text.slice(1, 2) + text.slice(2, 3) === cat);
console.log(text.indexOf(cat), text.lastIndexOf(cat), text.indexOf("中"), text.indexOf(cat[1]!), text.lastIndexOf(cat[0]!));
console.log(text.slice(0, 2), cat[0], [cat[1], "x"].join("|"));
console.log(text.slice(0, 2).isWellFormed(), text.isWellFormed(), text.slice(0, 2).toWellFormed().length);
console.log([cat[0]!, cat[1]!].join("") === cat, `${cat[0]}${cat[1]}` === cat, cat.split("").length, cat.split("").join("") === cat);
let points = 0;
for (const point of text) points += point.length === 2 ? 10 : 1;
console.log(points, String.fromCharCode(0xd83d, 0xdc31) === cat, String.fromCodePoint(0x1f431) === cat);
console.log("z" < "🐱", "\uffff" > "🐱");
console.log("🐱".padStart(5, "ab"), "x".padEnd(4, "🐱").length, "🐱🐱".substring(3, 1).length);
// > 8 2 0
// > 55357 56369 128049 56369 NaN
// > true false true
// > 1 5 4 2 5
// > a� � �|x
// > false true 2
// > true true 2 true
// > 24 true true
// > true true
// > aba🐱 4 2
