const a = [2,,1,undefined,3];
console.log(a.map(x => x ?? 0), a.includes(undefined), a.indexOf(undefined));
console.log(a.sort(), a.join(":"));
console.log(a.splice(1, 2, 9), a, a.reverse(), a.slice(-2));
console.log([1,2,3].flatMap(x => [x,x]).reduce((x,y) => x+y));
console.log(Array.from("ab", (x,i) => x+i).filter(x => x !== "b1"));
// > [2, <hole>, 1, 0, 3] true 3
// > [1, 2, 3, undefined, <hole>] 1:2:3::
// > [2, 3] [<hole>, undefined, 9, 1] [<hole>, undefined, 9, 1] [9, 1]
// > 12
// > ["a0"]
