import { saddlePoints } from './saddle-points.ts'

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

type Point = { row: number; column: number }
function equalPoints(actual: Point[], expected: Point[]): void {
  if (actual.length !== expected.length) throw new Error(`expected ${expected.length} points, got ${actual.length}`)
  for (let i = 0; i < expected.length; i++) {
    if (actual[i].row !== expected[i].row || actual[i].column !== expected[i].column) {
      throw new Error(`at index ${i}, expected (${expected[i].row}, ${expected[i].column}), got (${actual[i].row}, ${actual[i].column})`)
    }
  }
}

runCase("Saddle Points > Can identify single saddle point", () => {
  const expected = [{ row: 2, column: 1 }]
  equalPoints(saddlePoints([
      [9, 8, 7],
      [5, 3, 2],
      [6, 6, 7],
    ]), expected)
})

runCase("Saddle Points > Can identify that empty matrix has no saddle points", () => {
  const expected: Point[] = []
  equalPoints(saddlePoints([[]]), expected)
})

runCase("Saddle Points > Can identify lack of saddle points when there are none", () => {
  const expected: Point[] = []
  equalPoints(saddlePoints([
      [1, 2, 3],
      [3, 1, 2],
      [2, 3, 1],
    ]), expected)
})

runCase("Saddle Points > Can identify multiple saddle points in a column", () => {
  const expected = [
    { row: 1, column: 2 },
    { row: 2, column: 2 },
    { row: 3, column: 2 },
  ]
  equalPoints(saddlePoints([
      [4, 5, 4],
      [3, 5, 5],
      [1, 5, 4],
    ]), expected)
})

runCase("Saddle Points > Can identify multiple saddle points in a row", () => {
  const expected = [
    { row: 2, column: 1 },
    { row: 2, column: 2 },
    { row: 2, column: 3 },
  ]
  equalPoints(saddlePoints([
      [6, 7, 8],
      [5, 5, 5],
      [7, 5, 6],
    ]), expected)
})

runCase("Saddle Points > Can identify saddle point in bottom right corner", () => {
  const expected = [{ row: 3, column: 3 }]
  equalPoints(saddlePoints([
      [8, 7, 9],
      [6, 7, 6],
      [3, 2, 5],
    ]), expected)
})

runCase("Saddle Points > Can identify saddle points in a non square matrix", () => {
  const expected = [
    { row: 1, column: 1 },
    { row: 1, column: 3 },
  ]
  equalPoints(saddlePoints([
      [3, 1, 3],
      [3, 2, 4],
    ]), expected)
})

runCase("Saddle Points > Can identify that saddle points in a single column matrix are those with the minimum value", () => {
  const expected = [
    { row: 2, column: 1 },
    { row: 4, column: 1 },
  ]
  equalPoints(saddlePoints([[2], [1], [4], [1]]), expected)
})

runCase("Saddle Points > Can identify that saddle points in a single row matrix are those with the maximum value", () => {
  const expected = [
    { row: 1, column: 2 },
    { row: 1, column: 4 },
  ]
  equalPoints(saddlePoints([[2, 5, 3, 5]]), expected)
})

console.log(`${passed} passed, ${failed} failed`)
