import { keep, discard } from './strain.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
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

runCase("strain > keeps on empty array returns empty array", () => {
  const predicate = (_: number): boolean => true
  equalNumbers(keep<number>([], predicate), [])
})

runCase("strain > keeps everything", () => {
  const predicate = (_: number): boolean => true
  equalNumbers(keep<number>([1, 3, 5], predicate), [1, 3, 5])
})

runCase("strain > keeps nothing", () => {
  const predicate = (_: number): boolean => false
  equalNumbers(keep<number>([1, 3, 5], predicate), [])
})

runCase("strain > keeps first and last", () => {
  const predicate = (e: number): boolean => e % 2 === 1
  equalNumbers(keep<number>([1, 2, 3], predicate), [1, 3])
})

runCase("strain > keeps neither first nor last", () => {
  const predicate = (e: number): boolean => e % 2 === 0
  equalNumbers(keep<number>([1, 2, 3], predicate), [2])
})

runCase("strain > keeps strings", () => {
  const words = ['apple', 'zebra', 'banana', 'zombies', 'cherimoya', 'zealot']
  const predicate = (word: string): boolean => word.indexOf('z') === 0
  const result = keep<string>(words, predicate)
  equalStrings(result, ['zebra', 'zombies', 'zealot'])
})

runCase("strain > keeps arrays", () => {
  const rows = [
    [1, 2, 3],
    [5, 5, 5],
    [5, 1, 2],
    [2, 1, 2],
    [1, 5, 2],
    [2, 2, 1],
    [1, 2, 5],
  ]
  const predicate = (row: number[]): boolean => row.indexOf(5) > -1
  const result = keep<number[]>(rows, predicate)
  equalNumberRows(result, [
    [5, 5, 5],
    [5, 1, 2],
    [1, 5, 2],
    [1, 2, 5],
  ])
})

runCase("strain > empty discard", () => {
  const predicate = (_: number): boolean => true
  equalNumbers(discard<number>([], predicate), [])
})

runCase("strain > discards everything", () => {
  const predicate = (_: number): boolean => true
  equalNumbers(discard<number>([1, 3, 5], predicate), [])
})

runCase("strain > discards nothing", () => {
  const predicate = (_: number): boolean => false
  equalNumbers(discard<number>([1, 3, 5], predicate), [1, 3, 5])
})

runCase("strain > discards first and last", () => {
  const predicate = (e: number): boolean => e % 2 === 1
  equalNumbers(discard<number>([1, 2, 3], predicate), [2])
})

runCase("strain > discards neither first nor last", () => {
  const predicate = (e: number): boolean => e % 2 === 0
  const result = discard<number>([1, 2, 3], predicate)
  equalNumbers(result, [1, 3])
})

runCase("strain > discards strings", () => {
  const words = ['apple', 'zebra', 'banana', 'zombies', 'cherimoya', 'zealot']
  const predicate = (word: string): boolean => word.indexOf('z') === 0
  const result = discard<string>(words, predicate)
  equalStrings(result, ['apple', 'banana', 'cherimoya'])
})

runCase("strain > discards arrays", () => {
  const rows = [
    [1, 2, 3],
    [5, 5, 5],
    [5, 1, 2],
    [2, 1, 2],
    [1, 5, 2],
    [2, 2, 1],
    [1, 2, 5],
  ]

  const predicate = (row: number[]): boolean => row.indexOf(5) > -1
  const result = discard<number[]>(rows, predicate)
  equalNumberRows(result, [
    [1, 2, 3],
    [2, 1, 2],
    [2, 2, 1],
  ])
})

console.log(`${passed} passed, ${failed} failed`)
