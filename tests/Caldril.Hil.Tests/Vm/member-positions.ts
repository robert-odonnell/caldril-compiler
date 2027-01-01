// spec: TS-FUNCTION-007(29), TS-PROFILE-010(3), TS-LIBRARY-011(23)
interface Source { read(key: string, fallback?: string): string | undefined }
class Data { read(key: string, fallback = "absent") { return key === "k" ? "one" : fallback; } }
const source: Source = new Data();
type Actions = { [K in "first" | "last"]: () => string | undefined };
const actions: Actions = { first: () => source.read("k"), last: () => source.read("x", "two") };
console.log(actions.first(), actions.last(), source.read("empty"));
console.log(...new Map([["key", 3]]));
// > one two absent
// > ["key", 3]
export {};
