var a = require("./a"), path = "./a"; console.log(require(path) === a, a.again, this === exports, module.exports === exports);
// Code that is not strict: `this` of a plain call is the global object, and giving a value to a name that nobody declares makes a member of it.
(function () { console.log(typeof this, this === globalThis); })();
try { require("./nope"); } catch (e) { console.log(e.code, e.message); } try { require("./broken"); } catch (e) { console.log(e.name); }
x = 1; console.log(x, delete globalThis.x, typeof x, 010, 09, "\101");
console.log((function f(b, b) { return b; })(1, 2), typeof (function () { return arguments; })() === "object" && "arguments", ((await) => await)(3), 1 < 2 > (0));
var half = require("./half"); console.log(half.seen, half.name);
function words(public, package) { return public + package; } var interface = 3; console.log(words(1, 2), interface);
class Hidden { #a = 1; static of(o) { return o?.#a; } } console.log(Hidden.of(new Hidden()), Hidden.of(null));
