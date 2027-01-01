async function go() {
    console.log("start");
    await 0;
    console.log("resumed");
    return 7;
}
setTimeout(() => { console.log("timer"); queueMicrotask(() => console.log("micro")) }, 10000);
setTimeout(() => console.log("last"), 10000);
go().then(x => console.log(x));
Promise.resolve().then(() => console.log("then"));
console.log("end");
// > start
// > end
// > resumed
// > then
// > 7
// > timer
// > micro
// > last
