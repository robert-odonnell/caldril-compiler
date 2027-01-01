// Which function a call can be said to run: the one that a type declares is not always the one that is there.
class Greeter { hi(n: number) { return n; } get name() { return "class"; } bye() { return 0; } }
const made = new Greeter();
const like: Greeter = { hi: n => n + 1, name: "plain", bye: () => 1 };       // no Greeter made it
export const both = () => [made.hi(1), like.hi(1), like.name];
made.bye = () => 2;
export const replaced = () => made.bye();

const fixed = { go: () => 1, run() { return 2; } };
const written = { go: () => 1 };
written.go = () => 2;
let other = { go: () => 1 };
other = { go: () => 3 };
export const goes = (given: typeof fixed) => [fixed.go(), fixed.run(), written.go(), other.go(), given.go()];

class Stack extends Array<number> { override push(...items: number[]) { return super.push(...items, 0); } }
export const pushed = (all: number[]) => all.push(1) + all.unshift(2);
export const stack = pushed(new Stack());

class Tracked implements Iterable<number> { *[Symbol.iterator]() { yield 1; } }
export function use(from: Map<string, number>) { return from.get("a"); }
export const views: Greeter[] = [like, { hi: n => n, name: "x", bye: () => 3 }];
export const walks = [...new Tracked()];
class Plain { value = 1; constructor(readonly kept: number) {} }
export const plain = new Plain(2).value;
