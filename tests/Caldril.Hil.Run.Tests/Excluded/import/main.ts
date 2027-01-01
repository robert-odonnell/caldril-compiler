// excludes: `import()`
export {};
console.log("start"); import("./part.ts").then(part => console.log("then", part.name)); console.log("end");
// > start
// > end
// > loaded
// > then part
