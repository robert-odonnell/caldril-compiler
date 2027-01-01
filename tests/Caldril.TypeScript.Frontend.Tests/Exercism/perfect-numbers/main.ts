import { classify } from './perfect-numbers.ts'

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

runCase("Perfect numbers > Smallest perfect number is classified correctly", () => {
  const expected = 'perfect'
  equalString(classify(6), expected)
})

runCase("Perfect numbers > Medium perfect number is classified correctly", () => {
  const expected = 'perfect'
  equalString(classify(28), expected)
})

runCase("Perfect numbers > Large perfect number is classified correctly", () => {
  const expected = 'perfect'
  equalString(classify(33550336), expected)
})

runCase("Abundant numbers > Smallest abundant number is classified correctly", () => {
  const expected = 'abundant'
  equalString(classify(12), expected)
})

runCase("Abundant numbers > Medium abundant number is classified correctly", () => {
  const expected = 'abundant'
  equalString(classify(30), expected)
})

runCase("Abundant numbers > Large abundant number is classified correctly", () => {
  const expected = 'abundant'
  equalString(classify(33550335), expected)
})

runCase("Abundant numbers > Perfect square abundant number is classified correctly", () => {
  const expected = 'abundant'
  equalString(classify(196), expected)
})

runCase("Deficient numbers > Smallest prime deficient number is classified correctly", () => {
  const expected = 'deficient'
  equalString(classify(2), expected)
})

runCase("Deficient numbers > Smallest non-prime deficient number is classified correctly", () => {
  const expected = 'deficient'
  equalString(classify(4), expected)
})

runCase("Deficient numbers > Medium deficient number is classified correctly", () => {
  const expected = 'deficient'
  equalString(classify(32), expected)
})

runCase("Deficient numbers > Large deficient number is classified correctly", () => {
  const expected = 'deficient'
  equalString(classify(33550337), expected)
})

runCase("Deficient numbers > Edge case (no factors other than itself) is classified correctly", () => {
  const expected = 'deficient'
  equalString(classify(1), expected)
})

runCase("Invalid inputs > Zero is rejected (not a natural number)", () => {
  throwsMessage(() => {
    classify(0)
  }, 'Classification is only possible for natural numbers.', false)
})

runCase("Invalid inputs > Negative integer is rejected (not a natural number)", () => {
  throwsMessage(() => {
    classify(-1)
  }, 'Classification is only possible for natural numbers.', false)
})

console.log(`${passed} passed, ${failed} failed`)
