// spec: TS-ARRAY-015(7)
function inspect(x: unknown, items: number[]) {
    if (!Array.isArray(x)) return;
    const seen = x.map((e, i) => {
        if (i === 0) items[1] = 9;
        return e === 9;
    });
    console.log(seen.join(), x.concat([3]).length, x.indexOf(9));
}
const numbers = [1, 2];
inspect(numbers, numbers);
// > false,true 3 1

// spec: TS-ASSIGN-027(3)
interface Results {
    keyed<T>(item: T): Map<string, T | number>;
    unique<T>(item: T): Set<T | undefined>;
}
class Factory implements Results {
    keyed<T>(item: T): Map<string, T | number> {
        return new Map<string, T | number>([["a", item], ["n", 1]]);
    }
    unique<T>(item: T): Set<T | undefined> { return new Set<T | undefined>([item, undefined]); }
}
const results: Results = new Factory();
console.log(results.keyed("q").get("a"), results.keyed(2).get("a"), results.unique(1).has(1));
// > q 2 true
