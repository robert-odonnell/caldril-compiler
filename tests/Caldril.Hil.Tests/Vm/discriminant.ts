type Expr = { kind: "num"; value: number } | { kind: "sum"; left: Expr; right: Expr };
function evaluate(e: Expr): number {
    switch (e.kind) {
        case "num": return e.value;
        case "sum": return evaluate(e.left) + evaluate(e.right);
    }
}
console.log(evaluate({ kind: "sum", left: { kind: "num", value: 4 }, right: { kind: "num", value: 5 } }));
// > 9
