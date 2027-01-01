// excludes: code made from text
const add = new Function("a", "b", "return a + b");
let local = 4;
console.log(eval("add(local, 3)"), add(1, 2));
// > 7 3
