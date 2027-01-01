// spec: INTRINSIC-014(4), INTRINSIC-014(5)
const pattern = /(?<first>a)|(😀)/du;
const match = pattern.exec("x😀")!;
const show = (text: string | undefined): string => text ?? "-";
console.log(pattern.hasIndices, pattern.flags, match, pattern.exec("x"));
for (let i = 0; i < match.length; ++i) console.log(show(match[i]));
const indices = match.indices!;
console.log(indices, indices.length, indices[0]![1], indices[1], indices[2]![0]);
console.log("ab".replace(/(a)/, (whole: string, ...rest: unknown[]) => rest.join(" ") + "|"));
const texts = ["\uE000", "😀"];
console.log(show(texts[3]), texts.sort().join(), [..."a😀b"].length);
console.log(show(match.groups!.first), match.indices!.groups!.first === undefined);
console.log(Array.isArray(match), Array.isArray(indices), "a".match(/a/g)?.input);
const named: string | undefined = match.groups!.first;
console.log(named);
// > true du ["😀", undefined, "😀"] null
// > 😀
// > -
// > 😀
// > [[1, 3], undefined, [1, 3]] 3 3 undefined 1
// > a 0 ab|b
// > - 😀, 3
// > - true
// > true true undefined
// > undefined
