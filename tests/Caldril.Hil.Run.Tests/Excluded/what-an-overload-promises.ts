// excludes: what an overload promises
export {};
function pick(x: string): string; function pick(x: number): number; function pick(x: unknown): unknown { return 1; }
const word = pick("a"); console.log(typeof word);
// > number
