//# A method called on a union of interfaces
interface Circle { kind: "circle"; area(scale: number): number }
interface Square { kind: "square"; area(scale?: number): number }
function show(shape: Circle | Square): string {
  return `${shape.kind} ${shape.area(2)}`;
}
const circle: Circle = { kind: "circle", area(scale) { return 3 * scale; } };
const square: Square = { kind: "square", area(scale = 1) { return 4 * scale; } };
console.log(show(circle), show(square));
//= circle 6 square 8

//# A method in one class, field in another
class Button { press(): string { return "pressed"; } }
class Key { press = (): string => "typed"; }
function use(input: Button | Key): string {
  const press = input.press;
  return press();
}
console.log(use(new Button()), use(new Key()));
//= pressed typed

//# shape.x += 1 on a union
interface Circle { kind: "circle"; x: number; radius: number }
interface Square { kind: "square"; x: number; side: number }
function move(shape: Circle | Square, dx: number): void {
  shape.x += dx;
}
const square: Square = { kind: "square", x: 1, side: 2 };
move(square, 4);
console.log(square.x);
//= 5

//# Writing through a union to a setter
class Plain { level = 0; }
class Limited {
  private current = 0;
  get level(): number { return this.current; }
  set level(value: number) { this.current = value > 10 ? 10 : value; }
}
function raise(target: Plain | Limited): number {
  target.level = 50;
  return target.level;
}
console.log(raise(new Plain()), raise(new Limited()));
//= 50 10

//# count(...discs) where a union is expected
interface Disc { kind: "disc"; radius: number }
interface Tile { kind: "tile"; side: number }
class Coin { radius = 1; kind: "disc" = "disc"; }
function count(...shapes: (Disc | Tile)[]): number {
  return shapes.filter((shape) => shape.kind === "disc").length;
}
const coins = [new Coin(), new Coin()];
console.log(count(...coins), count({ kind: "tile", side: 2 }, ...coins));
//= 2 2

//# A variable of an interface without members
interface Message {}
class Text implements Message { constructor(readonly text: string) {} }
const sent: Message[] = [];
const last: Message = new Text("hello");
sent.push(last, new Text("bye"));
console.log(sent.length, last instanceof Text ? last.text : "other");
//= 2 hello
