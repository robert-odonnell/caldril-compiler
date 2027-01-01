const xs = [1, 2];
xs.push(3, ...xs);
xs.unshift(...[4, 5]);
console.log(xs.join(), Math.max(...xs), Math.min(0, ...xs));
const letters = Array.from("cab");
console.log(letters.sort().join(""), [..."xyz"].length);
console.log(Array.from([5, 6], (x, i) => x + i).flatMap(n => [n, n]).join());
// > 4,5,1,2,3,1,2 5 0
// > abc 3
// > 5,5,7,7
