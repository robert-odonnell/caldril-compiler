import { findFewestCoins } from './change.ts'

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

runCase("Change > change for 1 cent", () => {
  equalNumbers(findFewestCoins([1, 5, 10, 25], 1), [1])
})

runCase("Change > single coin change", () => {
  equalNumbers(findFewestCoins([1, 5, 10, 25, 100], 25), [25])
})

runCase("Change > multiple coin change", () => {
  equalNumbers(findFewestCoins([1, 5, 10, 25, 100], 15), [5, 10])
})

runCase("Change > change with Lilliputian Coins", () => {
  equalNumbers(findFewestCoins([1, 4, 15, 20, 50], 23), [4, 4, 15])
})

runCase("Change > change with Lower Elbonia Coins", () => {
  equalNumbers(findFewestCoins([1, 5, 10, 21, 25], 63), [21, 21, 21])
})

runCase("Change > large target values", () => {
  equalNumbers(findFewestCoins([1, 2, 5, 10, 20, 50, 100], 999), [
    2, 2, 5, 20, 20, 50, 100, 100, 100, 100, 100, 100, 100, 100, 100,
  ])
})

runCase("Change > possible change without unit coins available", () => {
  equalNumbers(findFewestCoins([2, 5, 10, 20, 50], 21), [2, 2, 2, 5, 10])
})

runCase("Change > another possible change without unit coins available", () => {
  equalNumbers(findFewestCoins([4, 5], 27), [4, 4, 4, 5, 5, 5])
})

runCase("Change > a greedy approach is not optimal", () => {
  equalNumbers(findFewestCoins([1, 10, 11], 20), [10, 10])
})

runCase("Change > no coins make 0 change", () => {
  equalNumbers(findFewestCoins([1, 5, 10, 21, 25], 0), [])
})

runCase("Change > error testing for change smaller than the smallest of coins", () => {
  throwsMessage(() => { findFewestCoins([5, 10], 3) }, "can't make target with given coins", false)
})

runCase("Change > error if no combination can add up to target", () => {
  throwsMessage(() => { findFewestCoins([5, 10], 94) }, "can't make target with given coins", false)
})

runCase("Change > cannot find negative change values", () => {
  throwsMessage(() => { findFewestCoins([1, 2, 5], -5) }, "target can't be negative", false)
})

console.log(`${passed} passed, ${failed} failed`)
