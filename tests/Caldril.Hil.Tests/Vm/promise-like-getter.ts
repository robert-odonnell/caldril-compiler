// spec: CMP-HIL-020(7), CMP-HIL-020(8)
class Ticket {
    get then(): PromiseLike<number>["then"] {
        console.log("read");
        throw "missing";
    }
}
const ticket: PromiseLike<number> = new Ticket();
try {
    const p = Promise.resolve(ticket);
    console.log("queued");
    await p;
} catch (e) { console.log(e); }
export {};
// > read
// > queued
// > missing
