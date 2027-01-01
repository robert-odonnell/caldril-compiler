import { eggCount } from './eliuds-eggs.ts'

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

runCase("EliudsEggs > 0 eggs", () => {
  const expected = 0
  const actual = eggCount(0)
  equalNumber(actual, expected)
})

runCase("EliudsEggs > 1 egg", () => {
  const expected = 1
  const actual = eggCount(16)
  equalNumber(actual, expected)
})

runCase("EliudsEggs > 4 eggs", () => {
  const expected = 4
  const actual = eggCount(89)
  equalNumber(actual, expected)
})

runCase("EliudsEggs > 13 eggs", () => {
  const expected = 13
  const actual = eggCount(2000000000)
  equalNumber(actual, expected)
})

console.log(`${passed} passed, ${failed} failed`)
