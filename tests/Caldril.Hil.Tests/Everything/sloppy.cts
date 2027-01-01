var o: any = {}; with (o) { a; } function f() { return arguments[0]; }
function inner() { let x = 1; { let x = 2; with ({ x: 3 }) { x; a = x; } } }
"  ok".trimLeft();
/]/.test("]");
"abcd".substr(1, 2);
new SharedArrayBuffer(4).byteLength;
Atomics.load(new Int32Array(1), 0);
