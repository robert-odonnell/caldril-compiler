// AsyncGeneratorYield awaits the yielded value. Calls queue behind a suspended next.
async function* sub() { yield 1; return 2 }
async function* outer() { yield yield* sub(); return Promise.resolve(3) }
const i = outer();
Promise.all([i.next(), i.next(), i.next()]).then(xs => console.log(xs.map(x => x.value)));
// > [1, 2, 3]
