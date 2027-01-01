// spec: TS-ARRAY-007(1), TS-ASSIGN-027(4)
function values<T>(v: T): { items: T[] } { return { items: [v, v] }; }
function use<T>(v: T, actions: { text: (item: T) => string }) { return actions.text(v); }
console.log(values(3).items.join("!"));
console.log(use(values(4).items, { text: a => a.join("/") }));
// > 3!3
// > 4/4
