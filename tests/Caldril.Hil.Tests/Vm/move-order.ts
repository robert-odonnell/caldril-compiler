// spec: CMP-IR-015(1), VM-TRAP-005(2), OPCODE-006(1)
function bind(a: string, b: string, c: string): string { return a + b + c; }
function step(x: string): string { return x + "!"; }
function fail(x: string): string { if (x.length > 0) throw new Error("caught"); return "bad"; }
function run(x: string) {
    console.log(bind(x, x = step(x), x));
    const old = x;
    try { x = fail(x); } catch { console.log(old, x); }
    for (let i = 0; i < 2; i++) {
        console.log(bind(x, x = step(x), x));
    }
}
run("a");
// > aa!a!
// > a! a!
// > a!a!!a!!
// > a!!a!!!a!!!
