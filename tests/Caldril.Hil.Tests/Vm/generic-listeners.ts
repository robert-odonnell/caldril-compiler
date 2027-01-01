// spec: VM-VER-017(3), TS-ASSIGN-027(4)
interface EventData { id: number }
function send<T>(value: T, receive: (e: T) => void) { receive(value); }
function relay(receive: (e: EventData) => void) { send({ id: 4 }, receive); }
relay(e => console.log(e.id));
function test<T>(arg: T, checks: ((value: T) => boolean)[]) {
    for (const check of checks) console.log(check(arg));
}
test("ok", [s => s.length === 2, s => s === "no"]);
// > 4
// > true
// > false
