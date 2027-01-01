// excludes: a number as one of an enum
export {};
enum Color { Red = 1 } const any = (n: number): Color => n; console.log(any(7), Color[any(7)]);
// > 7 undefined
