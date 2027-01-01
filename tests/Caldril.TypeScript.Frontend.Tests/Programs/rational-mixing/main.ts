import { Fraction } from "./fraction.ts";

type Row = Fraction[];

class RecipeMatrix {
  private rows: Row[];
  constructor(rows: Row[]) {
    if (rows.length === 0 || rows.some((r) => r.length !== rows.length))
      throw new Error("expected square matrix");
    this.rows = rows.map((r) => [...r]);
  }
  static parse(lines: string[]): RecipeMatrix {
    return new RecipeMatrix(
      lines.map((line) => line.split(" ").map(Fraction.parse)),
    );
  }
  determinant(): Fraction {
    const a = this.rows.map((r) => [...r]);
    let value = Fraction.ONE;
    for (let col = 0; col < a.length; col++) {
      let row = col;
      while (row < a.length && a[row][col].numerator === 0) row++;
      if (row === a.length) return Fraction.ZERO;
      if (row !== col) {
        [a[row], a[col]] = [a[col], a[row]];
        value = value.negate();
      }
      const pivot = a[col][col];
      value = value.multiply(pivot);
      for (let r = col + 1; r < a.length; r++) {
        const scale = a[r][col].divide(pivot);
        for (let c = col; c < a.length; c++) {
          a[r][c] = a[r][c].subtract(scale.multiply(a[col][c]));
        }
      }
    }
    return value;
  }
  inverse(): RecipeMatrix {
    const n = this.rows.length;
    const a = this.rows.map((row, i) => [
      ...row,
      ...this.rows.map((_, j) => (i === j ? Fraction.ONE : Fraction.ZERO)),
    ]);
    for (let col = 0; col < n; col++) {
      let pivot = col;
      while (pivot < n && a[pivot][col].numerator === 0) pivot++;
      if (pivot === n)
        throw new Error("dependent ingredients at column " + (col + 1));
      if (pivot !== col) [a[col], a[pivot]] = [a[pivot], a[col]];
      const divisor = a[col][col];
      a[col] = a[col].map((x) => x.divide(divisor));
      for (let i = 0; i < n; i++) {
        if (i === col) continue;
        const multiple = a[i][col];
        a[i] = a[i].map((x, j) => x.subtract(multiple.multiply(a[col][j])));
      }
    }
    return new RecipeMatrix(a.map((row) => row.slice(n)));
  }
  apply(weights: Row): Row {
    if (weights.length !== this.rows.length)
      throw new Error("target dimension");
    return this.rows.map((row) =>
      row.reduce((sum, x, i) => sum.add(x.multiply(weights[i])), Fraction.ZERO),
    );
  }
  display(): string[] {
    return this.rows.map((row) => row.map((v) => v.toString()).join(" "));
  }
}

interface Recipe {
  label: string;
  formulas: string[];
  targets: string[][];
}

function mix(recipe: Recipe): void {
  console.log(recipe.label);
  const matrix = RecipeMatrix.parse(recipe.formulas);
  console.log("determinant " + matrix.determinant().toString());
  try {
    const inverse = matrix.inverse();
    for (const row of inverse.display()) console.log("inverse " + row);
    for (const target of recipe.targets) {
      const weights = inverse.apply(target.map(Fraction.parse));
      const restored = matrix.apply(weights);
      if (!restored.every((x, i) => x.equals(Fraction.parse(target[i]))))
        throw new Error("recipe check failed");
      const usable = weights.every((x) => x.numerator >= 0);
      console.log(
        `${target.join(":")} -> ${weights.map((x) => x.toString()).join(":")} (${usable ? "available" : "requires subtraction"})`,
      );
    }
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(error.message);
  }
}

const recipes: Recipe[] = [
  {
    label: "two stock solutions",
    formulas: ["1 1/4", "0 3/4"],
    targets: [
      ["1", "1"],
      ["0", "1"],
      ["3/4", "1/4"],
    ],
  },
  {
    label: "pivot exchange",
    formulas: ["0 1 1/2", "1/2 0 1/2", "1/2 0 0"],
    targets: [
      ["1", "2", "1"],
      ["1", "0", "1"],
      ["2", "1", "1"],
    ],
  },
  {
    label: "three mineral blend",
    formulas: ["1/2 1/4 1/3", "1/4 1/2 1/3", "1/4 1/4 1/3"],
    targets: [
      ["1", "2", "1"],
      ["2", "1", "1"],
      ["1", "1", "1"],
    ],
  },
  {
    label: "identical concentrates",
    formulas: ["1/3 1/3", "2/3 2/3"],
    targets: [["1", "2"]],
  },
];

for (const recipe of recipes) mix(recipe);

mix({
  label: "single concentrate",
  formulas: ["2/3"],
  targets: [["1/3"], ["0"], ["2"]],
});
