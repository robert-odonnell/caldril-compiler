import { largestProduct } from './largest-series-product.ts'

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

runCase("Largest Series Product > finds the largest product if span equals length", () => {
  equalNumber(largestProduct('29', 2), 18)
})

runCase("Largest Series Product > can find the largest product of 2 with numbers in order", () => {
  equalNumber(largestProduct('0123456789', 2), 72)
})

runCase("Largest Series Product > can find the largest product of 2", () => {
  equalNumber(largestProduct('576802143', 2), 48)
})

runCase("Largest Series Product > can find the largest product of 3 with numbers in order", () => {
  equalNumber(largestProduct('0123456789', 3), 504)
})

runCase("Largest Series Product > can find the largest product of 3", () => {
  equalNumber(largestProduct('1027839564', 3), 270)
})

runCase("Largest Series Product > can find the largest product of 5 with numbers in order", () => {
  equalNumber(largestProduct('0123456789', 5), 15120)
})

runCase("Largest Series Product > can get the largest product of a big number", () => {
  equalNumber(largestProduct('73167176531330624919225119674426574742355349194934', 6), 23520)
})

runCase("Largest Series Product > reports zero if the only digits are zero", () => {
  equalNumber(largestProduct('0000', 2), 0)
})

runCase("Largest Series Product > reports zero if all spans include zero", () => {
  equalNumber(largestProduct('99099', 3), 0)
})

runCase("Largest Series Product > rejects span longer than string length", () => {
  throwsMessage(() => { largestProduct('123', 4) }, 'Span must not exceed string length', true)
})

runCase("Largest Series Product > rejects empty string and nonzero span", () => {
  throwsMessage(() => { largestProduct('', 1) }, 'Span must not exceed string length', true)
})

runCase("Largest Series Product > rejects invalid character in digits", () => {
  throwsMessage(() => { largestProduct('1234a5', 2) }, 'Digits input must only contain digits', true)
})

runCase("Largest Series Product > rejects negative span", () => {
  throwsMessage(() => { largestProduct('12345', -1) }, 'Span must not be negative', true)
})

console.log(`${passed} passed, ${failed} failed`)
