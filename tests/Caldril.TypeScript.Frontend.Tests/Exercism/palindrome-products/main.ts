import { generate } from './palindrome-products.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function equalNumberRows(actual: readonly (readonly number[])[], expected: readonly (readonly number[])[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} rows, got ${actual.length}`)
  }
  for (let row = 0; row < expected.length; row++) {
    const values = actual.at(row)
    if (values === undefined) throw new Error(`missing row ${row}`)
    equalNumbers(values, expected[row])
  }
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

runCase("Palindromes > smallest palindrome from single digit factors", () => {
  const palindromes = generate({ maxFactor: 9, minFactor: 1 })
  const smallest = palindromes.smallest
  const expected = { value: 1, factors: [[1, 1]] }

  equalNumber(smallest.value, expected.value)
  equalNumberRows(sortFactors(smallest.factors), expected.factors)
})

runCase("Palindromes > largest palindrome from single digit factors", () => {
  const palindromes = generate({ maxFactor: 9, minFactor: 1 })
  const largest = palindromes.largest
  const expected = {
    value: 9,
    factors: [
      [1, 9],
      [3, 3],
    ],
  }

  equalNumber(largest.value, expected.value)
  equalNumberRows(sortFactors(largest.factors), expected.factors)
})

runCase("Palindromes > smallest palindrome from double digit factors", () => {
  const palindromes = generate({ maxFactor: 99, minFactor: 10 })
  const smallest = palindromes.smallest
  const expected = { value: 121, factors: [[11, 11]] }

  equalNumber(smallest.value, expected.value)
  equalNumberRows(sortFactors(smallest.factors), expected.factors)
})

runCase("Palindromes > largest palindrome from double digit factors", () => {
  const palindromes = generate({ maxFactor: 99, minFactor: 10 })
  const largest = palindromes.largest
  const expected = { value: 9009, factors: [[91, 99]] }

  equalNumber(largest.value, expected.value)
  equalNumberRows(sortFactors(largest.factors), expected.factors)
})

runCase("Palindromes > smallest palindrome from triple digit factors", () => {
  const palindromes = generate({
    maxFactor: 999,
    minFactor: 100,
  })
  const smallest = palindromes.smallest
  const expected = { value: 10201, factors: [[101, 101]] }

  equalNumber(smallest.value, expected.value)
  equalNumberRows(sortFactors(smallest.factors), expected.factors)
})

runCase("Palindromes > largest palindrome from triple digit factors", () => {
  const palindromes = generate({
    maxFactor: 999,
    minFactor: 100,
  })
  const largest = palindromes.largest
  const expected = { value: 906609, factors: [[913, 993]] }

  equalNumber(largest.value, expected.value)
  equalNumberRows(sortFactors(largest.factors), expected.factors)
})

runCase("Palindromes > smallest palindrome from four digit factors", () => {
  const palindromes = generate({
    maxFactor: 9999,
    minFactor: 1000,
  })
  const smallest = palindromes.smallest
  const expected = { value: 1002001, factors: [[1001, 1001]] }

  equalNumber(smallest.value, expected.value)
  equalNumberRows(sortFactors(smallest.factors), expected.factors)
})

runCase("Palindromes > largest palindrome from four digit factors", () => {
  const palindromes = generate({
    maxFactor: 9999,
    minFactor: 1000,
  })
  const largest = palindromes.largest
  const expected = { value: 99000099, factors: [[9901, 9999]] }

  equalNumber(largest.value, expected.value)
  equalNumberRows(sortFactors(largest.factors), expected.factors)
})

runCase("Palindromes > empty result for smallest if no palindrome in range", () => {
  const palindromes = generate({
    maxFactor: 1003,
    minFactor: 1002,
  })
  const smallest = palindromes.smallest

  equalNumber(smallest.value, null)
  equalNumber(smallest.factors.length, 0)
})

runCase("Palindromes > empty result for largest if no palindrome in range", () => {
  const palindromes = generate({ maxFactor: 15, minFactor: 15 })
  const largest = palindromes.largest

  equalNumber(largest.value, null)
  equalNumber(largest.factors.length, 0)
})

runCase("Palindromes > error for smallest if min is more than max", () => {
  throwsMessage(() => {
    const palindromes = generate({
      maxFactor: 1,
      minFactor: 10000,
    })

    // eslint-disable-next-line @typescript-eslint/no-unused-expressions
    palindromes.smallest
  }, 'min must be <= max', true)
})

runCase("Palindromes > error for largest if min is more than max", () => {
  throwsMessage(() => {
    const palindromes = generate({ maxFactor: 1, minFactor: 2 })

    // eslint-disable-next-line @typescript-eslint/no-unused-expressions
    palindromes.largest
  }, 'min must be <= max', true)
})

runCase("Palindromes > smallest product does not use the smallest factor", () => {
  const palindromes = generate({
    maxFactor: 4000,
    minFactor: 3215,
  })
  const smallest = palindromes.smallest
  const expected = { value: 10988901, factors: [[3297, 3333]] }

  equalNumber(smallest.value, expected.value)
  equalNumberRows(sortFactors(smallest.factors), expected.factors)
})

function sortFactors(factors: [number, number][]): number[][] {
  const rows: number[][] = []
  for (const pair of factors) {
    const row: number[] = [pair[0], pair[1]]
    rows.push(row.sort((a, b) => compareText(String(a), String(b))))
  }
  return rows.sort((a, b) => compareText(a.join(','), b.join(',')))
}

function compareText(a: string, b: string): number {
  if (a < b) return -1
  if (a > b) return 1
  return 0
}

console.log(`${passed} passed, ${failed} failed`)
