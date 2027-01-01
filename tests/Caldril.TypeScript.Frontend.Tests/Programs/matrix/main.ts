import { Matrix, DimensionError } from "./matrix.ts";

const a = Matrix.fromRows([
  [2, 1, -1],
  [-3, -1, 2],
  [-2, 1, 2],
]);
const b = Matrix.fromRows([
  [1, 2],
  [0, 1],
  [4, 0],
]);

console.log("A =");
console.log(a.toString());
console.log(`det(A) = ${Math.round(a.determinant() * 1e9) / 1e9}`);
console.log("A x B =");
console.log(a.multiply(b).toString());
console.log("B transposed =");
console.log(b.transpose().toString());
console.log("A + 2I =");
console.log(a.add(Matrix.identity(3).scale(2)).toString());

const inverse = a.inverse();
console.log("inverse(A) =");
console.log(inverse.toString());
console.log(`A x inverse(A) = I: ${a.multiply(inverse).equals(Matrix.identity(3))}`);

const solution = a.solve([8, -11, -3]);
console.log(`solve A x = [8, -11, -3]: x = [${solution.map((v) => Math.round(v * 1e9) / 1e9).join(", ")}]`);

const rotation = (degrees: number): Matrix => {
  const radians = (degrees * Math.PI) / 180;
  return Matrix.fromRows([
    [Math.cos(radians), -Math.sin(radians)],
    [Math.sin(radians), Math.cos(radians)],
  ]);
};
let turned = Matrix.identity(2);
for (let i = 0; i < 12; i++) {
  turned = turned.multiply(rotation(30));
}
console.log(`twelve 30-degree turns = identity: ${turned.equals(Matrix.identity(2))}`);
console.log("rotation(90) =");
console.log(rotation(90).toString(6));
console.log(`det(rotation(37)) = ${Math.round(rotation(37).determinant() * 1e12) / 1e12}`);

const hilbert = new Matrix(4, 4).map((_, r, c) => 1 / (r + c + 1));
console.log(`det(hilbert 4) = ${hilbert.determinant().toExponential(6)}`);
console.log(`hilbert x inverse = I: ${hilbert.multiply(hilbert.inverse()).equals(Matrix.identity(4), 1e-6)}`);

const failures: (() => unknown)[] = [
  () => a.multiply(a.transpose().multiply(b).transpose()),
  () => b.determinant(),
  () => a.add(b),
  () => Matrix.fromRows([[1, 2], [3]]),
  () => Matrix.fromRows([[1, 2], [2, 4]]).inverse(),
];
for (const failure of failures) {
  try {
    failure();
    console.log("no error");
  } catch (e) {
    if (e instanceof DimensionError) {
      console.log(`dimension error: ${e.message}`);
    } else if (e instanceof Error) {
      console.log(`error: ${e.message}`);
    }
  }
}
