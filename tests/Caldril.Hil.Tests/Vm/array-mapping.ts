// spec: TS-ARRAY-007(1)
const columns: (string | undefined | null)[] = ["a", undefined, null, "b"];
console.log(columns.join("|"), [[1, 2], [3]].join("/"));
// > a|||b 1,2/3
class Label {
    constructor(readonly name: string) {}
    toString(): string { if (this.name === "a") labels.length = 1; return this.name; }
}
const labels = [new Label("a"), new Label("b")];
console.log(labels.join("|"));
// > a|
const letters = Array.from("a🌱", (letter, i) => letter + i);
console.log(letters.join(), [1, 2].map((...args: unknown[]) => args.length).join());
// > a0,🌱1 3,3
const mixed: (Label | number | undefined)[] = [new Label("x"), undefined, 3];
console.log(mixed.join(":"));
// > x::3
