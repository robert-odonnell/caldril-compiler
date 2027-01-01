import { squareRoot } from './square-root.ts'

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

runCase("Square Root > root of 1", () => {
  equalNumber(squareRoot(1), 1)
})

runCase("Square Root > root of 4", () => {
  equalNumber(squareRoot(4), 2)
})

runCase("Square Root > root of 25", () => {
  equalNumber(squareRoot(25), 5)
})

runCase("Square Root > root of 81", () => {
  equalNumber(squareRoot(81), 9)
})

runCase("Square Root > root of 196", () => {
  equalNumber(squareRoot(196), 14)
})

runCase("Square Root > root of 65025", () => {
  equalNumber(squareRoot(65025), 255)
})

console.log(`${passed} passed, ${failed} failed`)
