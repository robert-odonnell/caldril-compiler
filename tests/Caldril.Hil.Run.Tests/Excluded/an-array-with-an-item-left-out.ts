// excludes: an array with an item left out
export {};
const list = [1]; list[2] = 3; let sum = 0; for (const n of list) sum += n; console.log(list.length, sum);
// > 3 NaN
