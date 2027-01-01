// spec: TS-ARRAY-015(3), INTRINSIC-013(1)
function show(value: unknown) { console.log(value); }
show(/(a)|(b)/.exec("a"));
show(new Uint8Array([3, 4]));
show(/(a)|(b)/d.exec("a")?.indices);
// > ["a", "a", undefined]
// > Uint8Array(2) [3, 4]
// > [[0, 1], [0, 1], undefined]
