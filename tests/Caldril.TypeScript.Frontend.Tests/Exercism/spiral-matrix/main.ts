import { ofSize } from './spiral-matrix.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

function equalNumberRows(actual: readonly (readonly number[])[], expected: readonly (readonly number[])[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} rows, got ${actual.length}`)
  }
  for (let row = 0; row < expected.length; row++) equalNumbers(actual[row], expected[row])
}

runCase("Spiral Matrix > empty spiral", () => {
  const expected: number[][] = []
  const actual = ofSize(0)
  equalNumberRows(actual, expected)
})

runCase("Spiral Matrix > trivial spiral", () => {
  const expected = [[1]]
  const actual = ofSize(1)
  equalNumberRows(actual, expected)
})

runCase("Spiral Matrix > spiral of size 2", () => {
  const expected = [
    [1, 2],
    [4, 3],
  ]
  const actual = ofSize(2)
  equalNumberRows(actual, expected)
})

runCase("Spiral Matrix > spiral of size 3", () => {
  const expected = [
    [1, 2, 3],
    [8, 9, 4],
    [7, 6, 5],
  ]
  const actual = ofSize(3)
  equalNumberRows(actual, expected)
})

runCase("Spiral Matrix > spiral of size 4", () => {
  const expected = [
    [1, 2, 3, 4],
    [12, 13, 14, 5],
    [11, 16, 15, 6],
    [10, 9, 8, 7],
  ]
  const actual = ofSize(4)
  equalNumberRows(actual, expected)
})

runCase("Spiral Matrix > spiral of size 5", () => {
  const expected = [
    [1, 2, 3, 4, 5],
    [16, 17, 18, 19, 6],
    [15, 24, 25, 20, 7],
    [14, 23, 22, 21, 8],
    [13, 12, 11, 10, 9],
  ]
  const actual = ofSize(5)
  equalNumberRows(expected, actual)
})

console.log(`${passed} passed, ${failed} failed`)
