// spec: VM-EXEC-010(2)
const counts = new Map<string, number>();
const flags = new Map<string, boolean>();
let calls = 0;
function fallback() { return ++calls; }
counts.set("zero", 0);
flags.set("no", false);
console.log(counts.get("zero") ?? fallback(), counts.get("missing") ?? fallback(), calls);
console.log(flags.get("no") ?? true, flags.get("missing") ?? true);
// > 0 1 1
// > false true
