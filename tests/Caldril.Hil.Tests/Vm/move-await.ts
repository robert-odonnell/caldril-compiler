// spec: CMP-IR-015(1), OPCODE-006(1)
function join(a: string, b: string, c: string): string { return a + b + c; }
async function run(x: string) {
    const saved = x;
    console.log(join(x, x = await Promise.resolve("b"), x), saved);
}
await run("a");
// > abb a
