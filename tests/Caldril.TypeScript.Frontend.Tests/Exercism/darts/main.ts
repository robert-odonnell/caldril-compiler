import { score } from './darts.ts'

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

runCase("Darts > Missed target", () => {
  equalNumber(score(-9, 9), 0)
})

runCase("Darts > On the outer circle", () => {
  equalNumber(score(0, 10), 1)
})

runCase("Darts > On the middle circle", () => {
  equalNumber(score(-5, 0), 5)
})

runCase("Darts > On the inner circle", () => {
  equalNumber(score(0, -1), 10)
})

runCase("Darts > Exactly on centre", () => {
  equalNumber(score(0, 0), 10)
})

runCase("Darts > Near the centre", () => {
  equalNumber(score(-0.1, -0.1), 10)
})

runCase("Darts > Just within the inner circle", () => {
  equalNumber(score(0.7, 0.7), 10)
})

runCase("Darts > Just outside the inner circle", () => {
  equalNumber(score(0.8, -0.8), 5)
})

runCase("Darts > Just within the middle circle", () => {
  equalNumber(score(-3.5, 3.5), 5)
})

runCase("Darts > Just outside the middle circle", () => {
  equalNumber(score(-3.6, -3.6), 1)
})

runCase("Darts > Just within the outer circle", () => {
  equalNumber(score(-7.0, 7.0), 1)
})

runCase("Darts > Just outside the outer circle", () => {
  equalNumber(score(7.1, -7.1), 0)
})

runCase("Darts > Asymmetric position between the inner and middle circles", () => {
  equalNumber(score(0.5, -4), 5)
})

console.log(`${passed} passed, ${failed} failed`)
