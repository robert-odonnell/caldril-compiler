import { Series } from './series.ts'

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

runCase("Series > slices of one from one", () => {
  equalNumberRows(new Series('1').slices(1), [[1]])
})

runCase("Series > slices of one from two", () => {
  equalNumberRows(new Series('12').slices(1), [[1], [2]])
})

runCase("Series > slices of two", () => {
  equalNumberRows(new Series('35').slices(2), [[3, 5]])
})

runCase("Series > slices of two overlap", () => {
  equalNumberRows(new Series('9142').slices(2), [
    [9, 1],
    [1, 4],
    [4, 2],
  ])
})

runCase("Series > slices can include duplicates", () => {
  equalNumberRows(new Series('777777').slices(3), [
    [7, 7, 7],
    [7, 7, 7],
    [7, 7, 7],
    [7, 7, 7],
  ])
})

runCase("Series > slices of long series", () => {
  equalNumberRows(new Series('918493904243').slices(5), [
    [9, 1, 8, 4, 9],
    [1, 8, 4, 9, 3],
    [8, 4, 9, 3, 9],
    [4, 9, 3, 9, 0],
    [9, 3, 9, 0, 4],
    [3, 9, 0, 4, 2],
    [9, 0, 4, 2, 4],
    [0, 4, 2, 4, 3],
  ])
})

runCase("Series > slice length is too large", () => {
  throwsMessage(() => {
    new Series('12345').slices(6)
  }, 'slice length cannot be greater than series length', true)
})

runCase("Series > slice length is way too large", () => {
  throwsMessage(() => {
    new Series('12345').slices(42)
  }, 'slice length cannot be greater than series length', true)
})

runCase("Series > slice length cannot be zero", () => {
  throwsMessage(() => {
    new Series('12345').slices(0)
  }, 'slice length cannot be zero', true)
})

runCase("Series > slice length cannot be negative", () => {
  throwsMessage(() => {
    new Series('123').slices(-1)
  }, 'slice length cannot be negative', true)
})

runCase("Series > empty series is invalid", () => {
  throwsMessage(() => {
    new Series('').slices(1)
  }, 'series cannot be empty', true)
})

console.log(`${passed} passed, ${failed} failed`)
