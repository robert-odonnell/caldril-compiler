// excludes: a type test that the program wrote
export {};
function isText(x: unknown): x is string { return true; }
const value: unknown = 5; if (isText(value)) console.log(value.length);
// > undefined
