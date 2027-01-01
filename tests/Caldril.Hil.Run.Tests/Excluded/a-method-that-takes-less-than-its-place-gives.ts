// excludes: a method that takes less than its place gives
export {};
interface Click { x: number; } interface Handler { go(e: Click | string): string; }
class Clicks { go(e: Click) { return "x is " + e.x; } } const h: Handler = new Clicks(); console.log(h.go({ x: 1 }));
// > x is 1
