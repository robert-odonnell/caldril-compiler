import { sum } from './sum-of-multiples.ts'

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

runCase("Sum Of Multiples > no multiples within limit", () => {
  equalNumber(sum([3, 5], 1), 0)
})

runCase("Sum Of Multiples > one factor has multiples within limit", () => {
  equalNumber(sum([3, 5], 4), 3)
})

runCase("Sum Of Multiples > more than one multiple within limit", () => {
  equalNumber(sum([3], 7), 9)
})

runCase("Sum Of Multiples > more than one factor with multiples within limit", () => {
  equalNumber(sum([3, 5], 10), 23)
})

runCase("Sum Of Multiples > each multiple is only counted once", () => {
  equalNumber(sum([3, 5], 100), 2318)
})

runCase("Sum Of Multiples > a much larger limit", () => {
  equalNumber(sum([3, 5], 1000), 233168)
})

runCase("Sum Of Multiples > three factors", () => {
  equalNumber(sum([7, 13, 17], 20), 51)
})

runCase("Sum Of Multiples > factors not relatively prime", () => {
  equalNumber(sum([4, 6], 15), 30)
})

runCase("Sum Of Multiples > some pairs of factors relatively prime and some not", () => {
  equalNumber(sum([5, 6, 8], 150), 4419)
})

runCase("Sum Of Multiples > one factor is a multiple of another", () => {
  equalNumber(sum([5, 25], 51), 275)
})

runCase("Sum Of Multiples > much larger factors", () => {
  equalNumber(sum([43, 47], 10000), 2203160)
})

runCase("Sum Of Multiples > all numbers are multiples of 1", () => {
  equalNumber(sum([1], 100), 4950)
})

runCase("Sum Of Multiples > no factors means an empty sum", () => {
  equalNumber(sum([], 10000), 0)
})

runCase("Sum Of Multiples > the only multiple of 0 is 0", () => {
  equalNumber(sum([0], 1), 0)
})

runCase("Sum Of Multiples > the factor 0 does not affect the sum of multiples of other factors", () => {
  equalNumber(sum([3, 0], 4), 3)
})

runCase("Sum Of Multiples > solutions using include-exclude must extend to cardinality greater than 3", () => {
  equalNumber(sum([2, 3, 5, 7, 11], 10000), 39614537)
})

console.log(`${passed} passed, ${failed} failed`)
