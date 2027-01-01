// spec: RMOD-IDENTITY-005(1)
interface Link<T> { value: T; next?: Link<T>; }
const a: Link<number> = { value: 1, next: { value: 2 } };
const b: Link<string> = { value: "a", next: { value: "b" } };
function second<T>(x: Link<T>) { return x.next?.value; }
console.log(second(a), second(b));
// > 2 b
interface Left { right?: Right; value: number; }
interface Right { left: Left; }
const left: Left = { value: 3, right: undefined };
const right: Right = { left };
left.right = right;
console.log(left.right?.left === left, right.left.value);
// > true 3
