// spec: TS-ARRAY-001(8)
interface State { readonly n: number | null }
const step = (state: State, n: number) => ({ n: (state.n ?? 0) + n });
console.log([1, 2].reduce<State>(step, { n: null }).n);
console.log([1, 2].reduceRight<State>(step, { n: null }).n);
// > 3
// > 3
