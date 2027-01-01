import { Matrix } from './matrix.ts'

let passed = 0
let failed = 0

function runCase(label: string, body: () => void): void {
  try {
    body()
    passed++
    console.log(`ok ${label}`)
  } catch (error) {
    failed++
    const detail = error instanceof Error ? error.message : 'unexpected thrown object'
    console.log(`FAIL ${label}: ${detail}`)
  }
}

function equalNumbers(actual: readonly number[] | undefined, expected: readonly number[]): void {
  if (actual === undefined) throw new Error('Missing row or column')
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

runCase("Matrix > extract row from one number matrix", () => {
  const expected = [1]
  equalNumbers(new Matrix('1').rows.at(0), expected)
})

runCase("Matrix > can extract row", () => {
  const expected = [3, 4]
  equalNumbers(new Matrix('1 2\n3 4').rows.at(1), expected)
})

runCase("Matrix > extract row where numbers have different widths", () => {
  const expected = [10, 20]
  equalNumbers(new Matrix('1 2\n10 20').rows.at(1), expected)
})

runCase("Matrix > can extract row from non-square matrix", () => {
  const expected = [7, 8, 9]
  equalNumbers(new Matrix('1 2 3\n4 5 6\n7 8 9\n8 7 6').rows.at(2), expected)
})

runCase("Matrix > extract column from one number matrix", () => {
  const expected = [1]
  equalNumbers(new Matrix('1').columns.at(0), expected)
})

runCase("Matrix > can extract column", () => {
  const expected = [3, 6, 9]
  equalNumbers(new Matrix('1 2 3\n4 5 6\n7 8 9').columns.at(2), expected)
})

runCase("Matrix > can extract column from non-square matrix", () => {
  const expected = [3, 6, 9, 6]
  equalNumbers(new Matrix('1 2 3\n4 5 6\n7 8 9\n8 7 6').columns.at(2), expected)
})

runCase("Matrix > extract column where numbers have different widths", () => {
  const expected = [1903, 3, 4]
  equalNumbers(new Matrix('89 1903 3\n18 3 1\n9 4 800').columns.at(1), expected)
})

console.log(`${passed} passed, ${failed} failed`)
