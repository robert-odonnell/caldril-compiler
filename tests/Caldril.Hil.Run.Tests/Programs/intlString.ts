// ECMA-402, CompareStrings and CreateSegmentsObject.
const byNumber = new Intl.Collator("en", { numeric: true });
console.log(byNumber.compare("row12", "row3") > 0);
const pieces = new Intl.Segmenter("fr").segment("e\u0301té");
console.log(pieces.containing(1).index, Array.from(pieces, piece => piece.index).join(","));
console.log("i".toLocaleUpperCase("tr"));
// > true
// > 0 0,2,3
// > İ
