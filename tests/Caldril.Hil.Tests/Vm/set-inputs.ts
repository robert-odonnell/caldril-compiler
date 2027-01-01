// spec: TS-ARRAY-012(6)
interface Result<T> { items: T[] }
class Source<T> {
    constructor(private values: T[]) {}
    select(): Result<T> { return { items: this.values.filter(() => true) }; }
}
const rows = new Source([1, 2, 1]);
const keys = new Set(rows.select().items);
const values = Array.from(keys);
values.push(7);
console.log(values.join(), keys.size);
// > 1,2,7 2
