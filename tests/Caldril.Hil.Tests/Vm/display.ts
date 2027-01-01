const a = Array.of(1, 2, 3);
console.log(a.concat(4, [5]), { label: "ok", values: Array.from(a) });
// > [1, 2, 3, 4, 5] { label: "ok", values: [1, 2, 3] }
