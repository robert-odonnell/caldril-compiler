// spec: INTRINSIC-STRING-022(1), INTRINSIC-STRING-023(1-3)
function prefix(text: string) { return text.startsWith("#"); }
console.log(prefix(""), prefix("#x"), prefix("x#"));
// > false true false
const text = "a😀b😀";
console.log(text.indexOf("😀"), text.indexOf("b", 2.9), text.indexOf("", Infinity));
// > 1 3 6
console.log(text.startsWith("😀", 1.9), text.startsWith("a", NaN), text.startsWith("", Infinity));
// > true true true
console.log(text.indexOf("\uDE00"), text.split("😀").join("|"), text.split("\uD83D").length);
// > 2 a|b| 3
