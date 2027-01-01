import { find } from './binary-search.ts'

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

runCase("Binary Search > finds a value in an array with one element", () => {
  equalNumber(find([6], 6), 0)
})

runCase("Binary Search > finds a value in the middle of an array", () => {
  const array = [1, 3, 4, 6, 8, 9, 11]
  equalNumber(find(array, 6), 3)
})

runCase("Binary Search > finds a value at the beginning of an array", () => {
  const array = [1, 3, 4, 6, 8, 9, 11]
  equalNumber(find(array, 1), 0)
})

runCase("Binary Search > finds a value at the end of an array", () => {
  const array = [1, 3, 4, 6, 8, 9, 11]
  equalNumber(find(array, 11), 6)
})

runCase("Binary Search > finds a value in an array of odd length", () => {
  const array = [1, 3, 5, 8, 13, 21, 34, 55, 89, 144, 233, 377, 634]
  equalNumber(find(array, 144), 9)
})

runCase("Binary Search > finds a value in an array of even length", () => {
  const array = [1, 3, 5, 8, 13, 21, 34, 55, 89, 144, 233, 377]
  equalNumber(find(array, 21), 5)
})

runCase("Binary Search > identifies that a value is not included in the array", () => {
  const array = [1, 3, 4, 6, 8, 9, 11]
  throwsMessage(() => { find(array, 7) }, 'Value not in array', true)
})

runCase("Binary Search > a value smaller than the array's smallest value is not found", () => {
  const array = [1, 3, 4, 6, 8, 9, 11]
  throwsMessage(() => { find(array, 0) }, 'Value not in array', true)
})

runCase("Binary Search > a value larger than the array's largest value is not found", () => {
  const array = [1, 3, 4, 6, 8, 9, 11]
  throwsMessage(() => { find(array, 13) }, 'Value not in array', true)
})

runCase("Binary Search > nothing is found in an empty array", () => {
  throwsMessage(() => { find([], 1) }, 'Value not in array', true)
})

runCase("Binary Search > nothing is found when the left and right bounds cross", () => {
  throwsMessage(() => { find([1, 2], 0) }, 'Value not in array', true)
})

console.log(`${passed} passed, ${failed} failed`)
