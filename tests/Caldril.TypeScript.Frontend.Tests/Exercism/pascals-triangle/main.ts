import { Triangle } from './pascals-triangle.ts'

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
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function equalNumberRows(actual: readonly (readonly number[])[], expected: readonly (readonly number[])[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} rows, got ${actual.length}`)
  }
  for (let row = 0; row < expected.length; row++) {
    const values = actual.at(row)
    if (values === undefined) throw new Error(`missing row ${row}`)
    equalNumbers(values, expected[row])
  }
}

runCase("Triangle > with one row", () => {
  equalNumberRows(new Triangle(1).rows, [[1]])
})

runCase("Triangle > with two rows", () => {
  equalNumberRows(new Triangle(2).rows, [[1], [1, 1]])
})

runCase("Triangle > with three rows", () => {
  equalNumberRows(new Triangle(3).rows, [[1], [1, 1], [1, 2, 1]])
})

runCase("Triangle > last row", () => {
  equalNumbers(new Triangle(4).lastRow, [1, 3, 3, 1])
})

runCase("Triangle > fifth row", () => {
  equalNumbers(new Triangle(5).lastRow, [1, 4, 6, 4, 1])
})

runCase("Triangle > twentieth row", () => {
  const twentieth = [
    1, 19, 171, 969, 3876, 11628, 27132, 50388, 75582, 92378, 92378, 75582,
    50388, 27132, 11628, 3876, 969, 171, 19, 1,
  ]
  equalNumbers(new Triangle(20).lastRow, twentieth)
})

console.log(`${passed} passed, ${failed} failed`)
