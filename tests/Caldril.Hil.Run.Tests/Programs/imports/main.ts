import { n } from "./other";
try { n = 2 } catch (e: any) { console.log(e.name, n) }
async function run() {
    const a = await import("./other");
    console.log(a.n, a === await import("./other"));
}
run();
// > TypeError 1
// > 1 true
