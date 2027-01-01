// spec: VM-LAYOUT-011(5)
type Query = {kind: "phrase", terms: readonly {term: string}[]} | {kind: "all"};
class Search {
    phrase(terms: readonly {term: string}[]) {
        const [first, ...rest] = terms;
        return first.term + rest.length;
    }
    find(q: Query) {
        return q.kind === "phrase" ? this.phrase(q.terms) : "";
    }
}
console.log(new Search().find({kind: "phrase", terms: ["a", "b"].map(term => ({term}))}));
// > a1

// spec: TS-PATTERN-005(2)
const scores = new Map<string, number>();
scores.set("id", 2);
console.log(Array.from(scores, ([k, v]) => k + v).join());
// > id2
