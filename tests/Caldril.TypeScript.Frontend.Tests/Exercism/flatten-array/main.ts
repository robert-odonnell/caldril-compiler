import { flatten } from './flatten-array.ts'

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

function equalFlattened(actual: unknown[], expected: number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual[i]
    if (typeof value !== 'number') throw new Error(`expected a number at index ${i}`)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

runCase("Flatten Array > empty", () => {
  const arr: unknown[] = []
  const expected: number[] = []
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > no nesting", () => {
  const arr: unknown[] = [0, 1, 2]
  const expected = [0, 1, 2]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > flattens a nested array", () => {
  const empty: unknown[] = []
  const inner: unknown[] = [empty]
  const arr: unknown[] = [inner]
  const expected: number[] = []
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > flattens array with just integers present", () => {
  const arr: unknown[] = [1, [2, 3, 4, 5, 6, 7], 8]
  const expected = [1, 2, 3, 4, 5, 6, 7, 8]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > 5 level nesting", () => {
  const arr: unknown[] = [0, 2, [[2, 3], 8, 100, 4, [[[50]]]], -2]
  const expected = [0, 2, 2, 3, 8, 100, 4, 50, -2]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > 6 level nesting", () => {
  const arr: unknown[] = [1, [2, [[3]], [4, [[5]]], 6, 7], 8]
  const expected = [1, 2, 3, 4, 5, 6, 7, 8]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > consecutive null values at the front of the array are omitted from the final result", () => {
  const arr: unknown[] = [undefined, undefined, 3]
  const expected = [3]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > consecutive null values in the middle of the array are omitted from the final result", () => {
  const arr: unknown[] = [1, undefined, undefined, 4]
  const expected = [1, 4]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > 6 level nest array with null values", () => {
  const arr: unknown[] = [0, 2, [[2, 3], 8, [[100]], undefined, [[undefined]]], -2]
  const expected = [0, 2, 2, 3, 8, 100, -2]
  equalFlattened(flatten(arr), expected)
})

runCase("Flatten Array > all values in nested array are null", () => {
  const expected: number[] = []
  const arr: unknown[] = [
      undefined,
      [[[undefined]]],
      undefined,
      undefined,
      [[undefined, undefined], undefined],
      undefined,
  ]
  equalFlattened(flatten(arr), expected)
})

console.log(`${passed} passed, ${failed} failed`)
