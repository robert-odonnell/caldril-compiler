// excludes: what the library leaves out
export {};
const write = (x: { a: number } | undefined): string => JSON.stringify(x); console.log(typeof write(undefined), write({ a: 1 }));
// > undefined {"a":1}
