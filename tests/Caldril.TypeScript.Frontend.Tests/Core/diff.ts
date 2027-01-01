//# level 4 for-await of a synchronous iterable lets a queued tick run before the body
const order: string[] = [];
async function each(): Promise<void> { for await (const n of [1]) order.push("item"); }
const loop = each();
const tick = Promise.resolve().then(() => { order.push("tick"); });
await loop;
await tick;
console.log(order.join());
//= tick,item

//# level 4 derived fields initialize after the base constructor returns
class A { constructor() { this.m(); } m(): void { } }
class B extends A { f?: number; override m(): void { this.f = 1; } }
console.log(new B().f);
//= undefined
