// excludes: a function that needs more than its place gives
export {};
const first: (...parts: string[]) => string = (word: string) => typeof word; console.log(first("a"), first());
// > string undefined
