// excludes: `arguments`
export {};
function count(x?: string) { console.log(arguments.length, arguments[0]); }
count();
count(undefined);
count("one");
// > 0 undefined
// > 1 undefined
// > 1 one
