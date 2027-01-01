// spec: TS-VALUE-014(1)
const reason = new Error("first");
reason.message = "second";
console.log(reason.stack?.split("\n")[0]);
// > Error: first
console.log(reason.stack?.includes(":2:"));
// > true
reason.stack = "replaced";
console.log(reason.stack);
// > replaced
