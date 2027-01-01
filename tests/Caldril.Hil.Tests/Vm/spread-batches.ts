// spec: TS-ARRAY-012(1). A spread takes its snapshot before the next item.
const source = [2, 3];
function change(n: number) { source[0] = n; return n; }
const items = [0, 1, ...source, change(4), 5, 6, ...source, 7, 8];
console.log(items.join(), source.join());
// > 0,1,2,3,4,5,6,4,3,7,8 4,3
