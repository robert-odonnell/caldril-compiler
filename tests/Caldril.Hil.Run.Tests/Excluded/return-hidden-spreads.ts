// excludes: copying what the type does not show
// spec: CMP-HIL-006(46,47)
export {};
interface Shown { a: number }
function copy(x: Shown) {
    const input = x;
    return { first: 0, ...input, last: true };
}
const left = { a: 1, secret: "s", 5: 9 };
const right = { 2: 5, before: false, a: 2, last: "old" };
const x = copy(left);
const y = copy(right);
x.a++;
console.log(Object.keys(x).join(), x.a, x.last, left.a);
console.log(Object.keys(y).join(), y.a, y.last, right.a);
// > 5,first,a,secret,last 2 true 1
// > 2,first,before,a,last 2 true 2
