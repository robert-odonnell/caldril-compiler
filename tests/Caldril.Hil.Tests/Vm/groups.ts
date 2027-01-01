// What a pattern finds is an array of texts, also beside an empty one.
const all = "a1b2".match(/\d/g) ?? [];
console.log(all.length, all.map(one => one + one).join());
for (const one of "a1".match(/x/g) ?? []) console.log(one);
function count(texts: string[]): number { return texts.length; }
const found = "abc".match(/b(c)/);
if (found) console.log(count(found), [...found].join("|"), found.length);
const [whole, first] = /(\d)-/.exec("1-") ?? [];
console.log(whole, first);
// > 2 11,22
// > 2 bc|c 2
// > 1- 1
