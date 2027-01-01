async function* numbers() { yield Promise.resolve(1); await 0; yield 2 }
async function run() {
    for await (const i of numbers()) console.log(i);
    for await (const x of [Promise.resolve(3)]) console.log(x);
    try { await Promise.reject("oops") } catch (e) { console.log(e) }
    console.log(await Promise.all([4, Promise.resolve(5)]));
}
run();
// > 1
// > 2
// > 3
// > oops
// > [4, 5]
