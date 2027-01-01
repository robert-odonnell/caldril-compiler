console.log("😀".length, "😀".charCodeAt(0), "😀".codePointAt(0), String.fromCodePoint(128512));
console.log("ab".padStart(5, "xy"), "012".substring(2,0), "123".slice(-2));
console.log("a,b,,c".split(","), "aba".replaceAll("a","$$x"), "à".normalize("NFD").length);
// > 2 55357 128512 😀
// > xyxab 01 23
// > ["a", "b", "", "c"] $xb$x 2
