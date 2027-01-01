// spec: TS-ASYNC-005(21), TS-ASYNC-008(12)
const tasks = new Map<string, Promise<number>>([["a", Promise.resolve(2)], ["b", Promise.resolve(5)]]);
const it = tasks.values();
it.next();
console.log((await Promise.all(it)).join(), await Promise.race(tasks.values()), await Promise.any(tasks.values()));
// > 5 2 2
const error = new Error("iterator");
function* failing() {
    yield Promise.reject<number>(new Error("first"));
    throw error;
}
const result = Promise.all(failing());
try { await result; } catch (e) { console.log(e === error); }
// > true
function* both() { yield Promise.resolve(3); yield Promise.reject<number>(4); }
for (const item of await Promise.allSettled(both())) console.log(item.status);
// > fulfilled
// > rejected
