const p = Promise.withResolvers<number>();
async function run() {
    console.log(await p.promise);
    console.log(await Array.fromAsync([Promise.resolve(1),2], async x => x*2));
    const x = await Promise.any([Promise.reject(2), "done"]);
    console.log(x);
    console.log(await Promise.allSettled([1,Promise.reject(2)]));
}
run();
p.resolve(3); p.reject(1);
// > 3
// > [2, 4]
// > done
// > [{ status: "fulfilled", value: 1 }, { status: "rejected", reason: 2 }]
