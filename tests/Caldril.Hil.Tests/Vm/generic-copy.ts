// spec: TS-ASSIGN-024(64), TS-PATTERN-025(5)
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T {
    const next = { ...item, [key]: value };
    return next;
}
interface Counter { label: string; count: number }
const initial: Counter = { label: "items", count: 1 };
const next = update(initial, "count", 2);
const alias: { count: number } = next;
alias.count++;
console.log(initial.count, next.count, alias === next);
console.log(Object.keys(next).join(), update(next, "label", "sum").label);
// > 1 3 true
// > label,count sum
