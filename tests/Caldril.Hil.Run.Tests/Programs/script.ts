// GlobalDeclarationInstantiation gives var and function declarations
// properties on the global object. Lexical declarations stay separate.
var score = 1;
let extra = 2;
function readScore() { return score }
console.log(this === globalThis, this.score, "extra" in this, this.readScore === readScore);
this.score = 3;
console.log(readScore());
score = 4;
this.readScore = () => 5;
console.log(this.score, readScore());
implicit = 6;
console.log(this.implicit, delete implicit);
const f = function self() { self = 123; return self };
console.log(f() === f);
// > true 1 false true
// > 3
// > 4 5
// > 6 true
// > true

// The host declarations do not supply runtime bindings.
let location = 6, status = 8;
function sum() { return location + status; }
status++;
console.log(sum(), "location" in globalThis, "status" in globalThis);
// > 15 false false
