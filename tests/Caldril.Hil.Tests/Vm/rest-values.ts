// spec: TS-FUNCTION-009(26)
type Item = number | string;
type Stored = ((...args: Item[]) => Item) | { name: string };
const entries = new Map<string, Stored>([
    ["first", value => String(value)],
    ["count", (...values) => values.length],
]);
function invoke(key: string, args: Item[]) {
    const fn = entries.get(key);
    if (typeof fn === "function") return fn(...args);
    return "-";
}
console.log(invoke("first", [1, 2]), invoke("count", [3, 4]), invoke("absent", []));
// > 1 2 -
