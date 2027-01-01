interface Circle { kind: "circle"; radius: number }
interface Square { kind: "square"; side: number }
type Shape = Circle | Square;

export function area(s: Shape): number {
  if (s.kind === "circle") return Math.PI * s.radius ** 2;
  return s.side * s.side;
}

export function kinds(x: string | number | boolean): number {
  switch (typeof x) {
    case "string": return x.length;
    case "number": return x;
    default: return 0;
  }
}

class Holder {
  held: string | undefined = "a";
  other = 0;
  drop() { this.held = undefined; }
  count() { this.other++; }

  // What `count` writes is not what was tested. What `drop` writes is.
  kept() { if (this.held !== undefined) { this.count(); return this.held.length; } return 0; }
  lost() { if (this.held !== undefined) { this.drop(); return this.held.length; } return 0; }
}

export function later(list: string[]) {
  let last: string | undefined = "x";
  list.forEach(() => { last = undefined; });
  return last;
}
export const holder = new Holder();
