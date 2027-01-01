// spec: VM-FIBER-006(4)
const mixed: (number | Promise<number>)[] = [1, Promise.resolve(4), 3];
console.log((await Promise.all(mixed)).join(), await Promise.race(mixed));
console.log(await Promise.any([Promise.reject<number>(2), Promise.resolve(7)]));
try { await Promise.any([Promise.reject<number>(1), Promise.reject<number>(2)]); }
catch (e) { if (e instanceof AggregateError) console.log(e.message, e.errors.length); }
const outcomes = await Promise.allSettled([Promise.reject<number>(1), Promise.resolve(9)]);
for (const outcome of outcomes) console.log(outcome.status);
// > 1,4,3 1
// > 7
// > All promises were rejected 2
// > rejected
// > fulfilled
