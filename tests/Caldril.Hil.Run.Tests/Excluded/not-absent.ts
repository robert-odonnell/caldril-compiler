// excludes: `!`
export {};
const users = new Map([["a", { name: "Ada" }]]); console.log(users.get("a")!.name); try { users.get("b")!.name; } catch (e) { console.log((e as Error).name); }
// > Ada
// > TypeError
