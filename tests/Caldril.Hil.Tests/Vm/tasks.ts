async function twice(n: number): Promise<number> {
    const value = await Promise.resolve(n);
    return value * 2;
}
const pending = twice(6);
console.log("started");
console.log(await pending);
// > started
// > 12

async function fail(): Promise<number> {
    await 0;
    throw new Error("later");
}
async function send(): Promise<number> {
    try { return fail(); }
    catch { return 0; }
    finally { console.log("done"); }
}
try { console.log(await send()); }
catch (e) { if (e instanceof Error) console.log(e.message); }
// > done
// > later
