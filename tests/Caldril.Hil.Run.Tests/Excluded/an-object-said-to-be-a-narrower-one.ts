// excludes: an object said to be a narrower one
export {};
class Shape {} class Circle extends Shape { r = 2; } class Square extends Shape { side = 3; }
const shapes: Shape[] = [new Circle(), new Square()]; console.log((shapes[0] as Circle).r, (shapes[1] as Circle).r);
// > 2 undefined
