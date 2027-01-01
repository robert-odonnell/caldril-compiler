import { steps } from './collatz-conjecture.ts'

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

function throwsMessage(action: () => void, expected: string, exact: boolean): void {
  try {
    action()
  } catch (error) {
    if (error instanceof Error) {
      const matches = exact ? error.message === expected : error.message.includes(expected)
      if (matches) return
      throw new Error(`expected error message ${expected}, got ${error.message}`)
    }
    throw new Error(`expected Error with message ${expected}, got a different exception`)
  }
  throw new Error(`expected Error with message ${expected}, but nothing was thrown`)
}

runCase("CollatzConjecture > zero steps for one", () => {
  const expected = 0
  equalNumber(steps(1), expected)
})

runCase("CollatzConjecture > divide if even", () => {
  const expected = 4
  equalNumber(steps(16), expected)
})

runCase("CollatzConjecture > even and odd steps", () => {
  const expected = 9
  equalNumber(steps(12), expected)
})

runCase("CollatzConjecture > Large number of even and odd steps", () => {
  const expected = 152
  equalNumber(steps(1000000), expected)
})

runCase("CollatzConjecture > zero is an error", () => {
  const expected = 'Only positive integers are allowed'
  throwsMessage(() => {
    steps(0)
  }, expected, false)
})

runCase("CollatzConjecture > negative value is an error", () => {
  const expected = 'Only positive integers are allowed'
  throwsMessage(() => {
    steps(-15)
  }, expected, false)
})

runCase("CollatzConjecture > non-integer value is an error", () => {
  const expected = 'Only positive integers are allowed'
  throwsMessage(() => {
    steps(3.1415)
  }, expected, false)
})

console.log(`${passed} passed, ${failed} failed`)
