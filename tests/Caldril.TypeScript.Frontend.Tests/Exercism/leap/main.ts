import { isLeap } from './leap.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("A leap year > year not divisible by 4 in common year", () => {
  equalBoolean(isLeap(2015), false)
})

runCase("A leap year > year divisible by 2, not divisible by 4 in common year", () => {
  equalBoolean(isLeap(1970), false)
})

runCase("A leap year > year divisible by 4, not divisible by 100 in leap year", () => {
  equalBoolean(isLeap(1996), true)
})

runCase("A leap year > year divisible by 4 and 5 is still a leap year", () => {
  equalBoolean(isLeap(1960), true)
})

runCase("A leap year > year divisible by 100, not divisible by 400 in common year", () => {
  equalBoolean(isLeap(2100), false)
})

runCase("A leap year > year divisible by 100 but not by 3 is still not a leap year", () => {
  equalBoolean(isLeap(1900), false)
})

runCase("A leap year > year divisible by 400 in leap year", () => {
  equalBoolean(isLeap(2000), true)
})

runCase("A leap year > year divisible by 400 but not by 125 is still a leap year", () => {
  equalBoolean(isLeap(2400), true)
})

runCase("A leap year > year divisible by 200, not divisible by 400 in common year", () => {
  equalBoolean(isLeap(1800), false)
})

console.log(`${passed} passed, ${failed} failed`)
