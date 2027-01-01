import { SparseMatrix } from "./matrix.ts";

function printMatrix(matrix: SparseMatrix): void {
  console.log(`${matrix.height}x${matrix.width}, ${matrix.nonzero} stored`);
  for (let row = 0; row < matrix.height; row++) {
    const line: number[] = [];
    for (let col = 0; col < matrix.width; col++) {
      line.push(matrix.get(row, col));
    }
    console.log(line.join(" "));
  }
}

const weights = new SparseMatrix(3, 5);
weights.set(0, 1, 3);
weights.set(0, 4, -2);
weights.set(2, 0, 4);
weights.set(1, 3, 7);
weights.set(2, 0, 5);
weights.set(1, 3, 0);
printMatrix(weights);
const reverse = weights.transpose();
printMatrix(reverse);
console.log(`weighted: ${weights.apply([1, 2, 3, 4, 5]).join(" ")}`);
console.log(`reverse: ${reverse.apply([2, 0, 3]).join(" ")}`);

try {
  weights.apply([1, 2]);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
