// spec: VM-VER-017(3), TS-CLASS-009(2), TS-PATTERN-019(42)
class NodeBase {
  read<R>(pick: (item: this) => R): R { return pick(this); }
}
class Keyed extends NodeBase { name = "leaf"; }
const key = (item: Keyed) => item.name;
const leaf = new Keyed();
console.log(leaf.read(key), new Set([key, key]).size);
function bindFirst<X, A extends unknown[], R>(f: (x: X, ...a: A) => R, x: X): (...a: A) => R {
  return (...a) => f(x, ...a);
}
const label = bindFirst((a: number, b: number, c: string) => (a + b) + c, 2);
console.log(label(3, "px"), label(5, "em"));
const quiet: () => void = (n?: number): string => {
  console.log(n === undefined);
  return "discarded";
};
quiet();
// > leaf 1
// > 5px 7em
// > true
