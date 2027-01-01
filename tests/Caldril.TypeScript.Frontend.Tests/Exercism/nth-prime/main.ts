import { nth } from './nth-prime.ts'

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

runCase("Prime > first", () => {
  equalNumber(nth(1), 2)
})

runCase("Prime > second", () => {
  equalNumber(nth(2), 3)
})

runCase("Prime > sixth", () => {
  equalNumber(nth(6), 13)
})

runCase("Prime > big prime", () => {
  equalNumber(nth(10001), 104743)
})

runCase("Prime > weird case", () => {
  throwsMessage(() => { nth(0) }, 'Prime is not possible', false)
})

console.log(`${passed} passed, ${failed} failed`)
