// excludes: a method given what it does not take
export {};
interface Click { x: number; } interface Handler { go(e: Click | string): string; }
class Clicks { go(e: Click) { return "x is " + e.x; } } const h: Handler = new Clicks(); console.log(h.go({ x: 1 }), h.go("key"));
// > x is 1 x is undefined
