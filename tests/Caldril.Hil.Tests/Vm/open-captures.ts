// spec: TS-REGEXP-010(2)
for (const [, a = "absent", b] of "ab b".matchAll(/(a)?(b)/g)) {
    console.log(a, b);
}
// > a b
// > absent b

// spec: TS-ARRAY-001(8)
type Tree = { kind: "end" } | { kind: "cell"; head: number; tail: Tree };
const tree = [4, 5].reduceRight<Tree>((tail, head) => ({ kind: "cell", head, tail }), { kind: "end" });
if (tree.kind === "cell") console.log(tree.head, tree.tail.kind);
// > 4 cell
