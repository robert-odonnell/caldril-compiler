// A typed visitor over a tree whose node kinds are keys of one interface, with a rewriter and a printer.
interface NodeMap {
  num: { value: number };
  name: { id: string };
  unary: { op: "-" | "!"; arg: Expr };
  binary: { op: "+" | "*" | "-"; left: Expr; right: Expr };
  call: { callee: string; args: Expr[] };
}
type Kind = keyof NodeMap;
type NodeOf<K extends Kind> = { [P in K]: { readonly kind: P } & Readonly<NodeMap[P]> }[K];
type Expr = NodeOf<Kind>;
type Visitor<R> = { [K in Kind]: (node: NodeOf<K>) => R };

function visit<R>(node: Expr, visitor: Visitor<R>): R {
  switch (node.kind) {
    case "num": return visitor.num(node);
    case "name": return visitor.name(node);
    case "unary": return visitor.unary(node);
    case "binary": return visitor.binary(node);
    case "call": return visitor.call(node);
    default: return node satisfies never;
  }
}

const num = (value: number): Expr => ({ kind: "num", value });
const id = (name: string): Expr => ({ kind: "name", id: name });
const binary = (left: Expr, op: NodeMap["binary"]["op"], right: Expr): Expr => ({ kind: "binary", op, left, right });

const print = (node: Expr): string => visit<string>(node, {
  num: n => String(n.value),
  name: n => n.id,
  unary: n => `${n.op}${print(n.arg)}`,
  binary: n => `(${print(n.left)} ${n.op} ${print(n.right)})`,
  call: n => `${n.callee}(${n.args.map(print).join(", ")})`,
});

function simplify(node: Expr): Expr {
  return visit<Expr>(node, {
    num: n => n,
    name: n => n,
    unary: n => {
      const arg = simplify(n.arg);
      if (arg.kind === "num" && n.op === "-") return num(-arg.value);
      if (arg.kind === "unary" && arg.op === n.op) return arg.arg;
      return { ...n, arg };
    },
    binary: n => {
      const left = simplify(n.left);
      const right = simplify(n.right);
      if (left.kind === "num" && right.kind === "num") {
        const operations = {
          "+": (a: number, b: number) => a + b,
          "-": (a: number, b: number) => a - b,
          "*": (a: number, b: number) => a * b,
        } satisfies Record<typeof n.op, (a: number, b: number) => number>;
        return num(operations[n.op](left.value, right.value));
      }
      if (n.op === "*" && [left, right].some(e => e.kind === "num" && e.value === 0)) return num(0);
      if (n.op === "+" && right.kind === "num" && right.value === 0) return left;
      return { ...n, left, right };
    },
    call: n => ({ ...n, args: n.args.map(simplify) }),
  });
}

function count(node: Expr): Partial<Record<Kind, number>> {
  const counts: Partial<Record<Kind, number>> = {};
  const walk = (e: Expr): void => {
    counts[e.kind] = (counts[e.kind] ?? 0) + 1;
    if (e.kind === "unary") walk(e.arg);
    else if (e.kind === "binary") [e.left, e.right].forEach(walk);
    else if (e.kind === "call") e.args.forEach(walk);
  };
  walk(node);
  return counts;
}

const tree: Expr = {
  kind: "call", callee: "max", args: [
    binary(binary(num(2), "*", num(3)), "+", num(0)),
    binary(id("x"), "+", binary(num(4), "-", num(4))),
    { kind: "unary", op: "!", arg: { kind: "unary", op: "!", arg: id("y") } },
  ],
};
console.log(print(tree));
console.log(print(simplify(tree)));
console.log(Object.entries(count(tree)).map(([k, n]) => `${k}=${n}`).join(" "));
