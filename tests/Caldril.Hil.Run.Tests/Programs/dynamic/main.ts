async function run() { console.log((await import("./other")).x) }
run();
console.log("first");
// > first
// > 4
