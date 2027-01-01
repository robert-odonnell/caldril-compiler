// spec: TS-FUNCTION-007(29), TS-GENERIC-002(21)
type Row<T> = { value: T; map<U>(f: (value: T) => U): Row<U> };
function row<T>(value: T): Row<T> {
    return { value, map<U>(f: (value: T) => U) { return row(f(value)); } };
}
interface Source { read(k: string): string | undefined; read<T>(k: string, fallback: T): string | T }
class Lookup {
    read(k: string): string | undefined;
    read<T>(k: string, fallback: T): string | T;
    read<T>(key: string, fallback?: T) { return key === "a" ? "found" : fallback; }
}
const source: Source = new Lookup();
const first = row(2).map(x => x + 3).map(x => "r" + x);
console.log(first.value, source.read("a"), source.read("b"), source.read("c", first) === first);
// > r5 found undefined true
