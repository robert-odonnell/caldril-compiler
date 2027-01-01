interface Reply { tag: "ok"; count: number }
function valid(x: unknown): x is Reply {
    return typeof x === "object" && x !== null;
}
const value: unknown = { tag: "ok", count: 7 };
if (valid(value)) console.log(value.count);
// > 7
