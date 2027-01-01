// OrdinaryCallBindThis and mapped arguments in a non-strict script.
function f(a: number) {
    arguments[0] = 2;
    console.log(a, this === globalThis);
    a = 3;
    console.log(arguments[0]);
    delete arguments[0];
    a = 4;
    console.log(arguments[0]);
}
f(1);
with ({ y: 4 }) { console.log(y) }
// > 2 true
// > 3
// > undefined
// > 4

// ECMAScript 10.4.4 and 17. A simple parameter list can be empty.
function plain() { return arguments.callee === plain; }
console.log(plain(), plain.caller, plain.arguments);
// > true null null

// Identifier references and DeleteBinding, ECMA-262 13.5.1 and 9.1.1.2.
function erase(parameter: number) {
    const region = { parameter: 5 };
    with (region) { console.log(delete parameter); }
    console.log(parameter, "parameter" in region, delete parameter);
}
erase(9);
// > true
// > 9 false false

// FunctionDeclarationInstantiation and catch parameters, ECMA-262 10.2.11 and B.3.4.
function again(n: number) {
    var n;
    var arguments;
    try { throw 6; } catch (x) { var x = 8; console.log(x); }
    console.log(n, arguments[0], typeof x);
}
again(7);
// > 8
// > 7 7 undefined

// Block-level function declarations, ECMA-262 B.3.2.1.
function scoped(input: number) {
    { function input() { return 12; } console.log(input()); }
    console.log(input);
}
scoped(8);
// > 12
// > 8

// Assignment keeps the binding even across a change to the scope object.
let total = 10;
const bag = { total: 2 };
with (bag) { total += (delete bag.total, 5); }
console.log(total, bag.total);
delete bag.total;
with (bag) { total += (bag.total = 4, 1); }
console.log(total, bag.total);
with (bag) { total &&= (delete bag.total, 9); }
console.log(total, bag.total);
// > 10 7
// > 11 4
// > 11 9
