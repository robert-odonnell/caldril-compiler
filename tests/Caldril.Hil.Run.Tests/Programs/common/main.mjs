import a, { one, f as call } from "./old/a.js"; import * as all from "./old/a.js"; import K from "./old/k.js"; import "./old/loose.js";
// The default of a CommonJS module is its `module.exports`, and its other names are the members of that.
console.log(one, call(), a === all.default, a.default, Object.keys(all).join());
console.log(K(), K.two, new K() instanceof K);
export { one as uno } from "./old/a.js"; import("./main.mjs").then(own => console.log(own.uno));
import("./old/k.js").then(m => console.log(m.default === K, m.two));
// > true true true true
// > object true
// > MODULE_NOT_FOUND Cannot find module './nope'
// > SyntaxError
// > 1 true undefined 8 9 A
// > 2 arguments 3 true
// > half whole
// > 3 3
// > 1 undefined
// > 1 undefined true d again,default,f,one
// > called 2 true
// > 1
// > true 2
