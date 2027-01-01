// spec: VM-EXEC-017(6), TS-ITERATION-006(15)
type Source = string | (() => Promise<Iterable<string>>);
async function run(input: Source) {
    if (typeof input === "function") return [...await input()].join();
    return input;
}
const f = async () => new Set(["one", "two"]);
console.log(await run(f), await run("text"), await run(async () => ["three"]));
// > one,two text three
