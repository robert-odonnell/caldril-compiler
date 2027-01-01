// excludes: unsupported regular expression
export {};
console.log(/(a)\1/.test("aa"), /(a)\1/.test("ab"));
// > true false
