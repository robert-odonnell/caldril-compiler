import { twoFer } from './two-fer.ts'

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

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("TwoFer > no name given", () => {
  const expected = 'One for you, one for me.'
  equalString(twoFer(), expected)
})

runCase("TwoFer > a name given", () => {
  const expected = 'One for Alice, one for me.'
  equalString(twoFer('Alice'), expected)
})

runCase("TwoFer > another name given", () => {
  const expected = 'One for Bob, one for me.'
  equalString(twoFer('Bob'), expected)
})

console.log(`${passed} passed, ${failed} failed`)
