// excludes: `arguments`
export {};
function count(this: void, ...given: unknown[]) { return arguments.length + ":" + arguments[1]; } console.log(count(1, "two", 3));
// > 3:two
