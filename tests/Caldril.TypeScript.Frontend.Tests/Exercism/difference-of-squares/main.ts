import { Squares } from './difference-of-squares.ts'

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

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

{
  const squares = new Squares(5)

  runCase("Squares > up to 5 > gets the square of sum", () => {
    equalNumber(squares.squareOfSum, 225)
  })

  runCase("Squares > up to 5 > gets the sum of squares", () => {
    equalNumber(squares.sumOfSquares, 55)
  })

  runCase("Squares > up to 5 > gets the difference", () => {
    equalNumber(squares.difference, 170)
  })
}

{
  const squares = new Squares(10)

  runCase("Squares > up to 10 > gets the square of sum", () => {
    equalNumber(squares.squareOfSum, 3025)
  })

  runCase("Squares > up to 10 > gets the sum of squares", () => {
    equalNumber(squares.sumOfSquares, 385)
  })

  runCase("Squares > up to 10 > gets the difference", () => {
    equalNumber(squares.difference, 2640)
  })
}

{
  const squares = new Squares(100)

  runCase("Squares > up to 100 > gets the square of sum", () => {
    equalNumber(squares.squareOfSum, 25502500)
  })

  runCase("Squares > up to 100 > gets the sum of squares", () => {
    equalNumber(squares.sumOfSquares, 338350)
  })

  runCase("Squares > up to 100 > gets the difference", () => {
    equalNumber(squares.difference, 25164150)
  })
}

console.log(`${passed} passed, ${failed} failed`)
