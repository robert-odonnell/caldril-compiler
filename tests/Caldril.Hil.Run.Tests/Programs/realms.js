// ECMA-262 9.3, Realms. Intrinsics belong to a realm, symbols and jobs to the agent.
let other = host.createRealm();
console.log(other.global.Array === Array, other.global.Symbol.iterator === Symbol.iterator);
let list = other.evalScript("let hidden = 7; [hidden]");
console.log(Array.isArray(list), list instanceof Array, list instanceof other.global.Array);
other.global.log = console.log;
other.evalScript("Promise.resolve().then(() => log(hidden))");
Promise.resolve().then(() => console.log(8));
// > false true
// > true false true
// > 7
// > 8
