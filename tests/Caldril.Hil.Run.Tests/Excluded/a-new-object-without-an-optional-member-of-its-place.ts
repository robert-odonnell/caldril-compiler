// excludes: a new object without an optional member of its place
export {};
// The object is surely one of this class, and so has no such member.
class Point { constructor(readonly x: number) {} } const shown: { readonly x: number; readonly label?: string } = new Point(2); console.log(shown.x, shown.label === undefined);
// > 2 true
