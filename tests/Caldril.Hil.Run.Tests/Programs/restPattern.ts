console.log(((...[a, b]) => a + b)(1, 2));
console.log(((...[x, , y = x]) => y)(4));
// > 3
// > 4
