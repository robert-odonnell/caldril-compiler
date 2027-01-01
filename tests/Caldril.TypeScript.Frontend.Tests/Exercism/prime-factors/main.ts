import { calculatePrimeFactors } from './prime-factors.ts'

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

runCase("calculatePrimeFactors > returns an empty array for 1", () => {
  equalNumbers(calculatePrimeFactors(1), [])
})

runCase("calculatePrimeFactors > factors 2", () => {
  equalNumbers(calculatePrimeFactors(2), [2])
})

runCase("calculatePrimeFactors > factors 3", () => {
  equalNumbers(calculatePrimeFactors(3), [3])
})

runCase("calculatePrimeFactors > factors 4", () => {
  equalNumbers(calculatePrimeFactors(4), [2, 2])
})

runCase("calculatePrimeFactors > factors 6", () => {
  equalNumbers(calculatePrimeFactors(6), [2, 3])
})

runCase("calculatePrimeFactors > factors 8", () => {
  equalNumbers(calculatePrimeFactors(8), [2, 2, 2])
})

runCase("calculatePrimeFactors > factors 9", () => {
  equalNumbers(calculatePrimeFactors(9), [3, 3])
})

runCase("calculatePrimeFactors > factors 12", () => {
  equalNumbers(calculatePrimeFactors(12), [2, 2, 3])
})

runCase("calculatePrimeFactors > factors 27", () => {
  equalNumbers(calculatePrimeFactors(27), [3, 3, 3])
})

runCase("calculatePrimeFactors > factors 625", () => {
  equalNumbers(calculatePrimeFactors(625), [5, 5, 5, 5])
})

runCase("calculatePrimeFactors > factors 901255", () => {
  equalNumbers(calculatePrimeFactors(901255), [5, 17, 23, 461])
})

runCase("calculatePrimeFactors > factors 93819012551", () => {
  equalNumbers(calculatePrimeFactors(93819012551), [11, 9539, 894119])
})

console.log(`${passed} passed, ${failed} failed`)
