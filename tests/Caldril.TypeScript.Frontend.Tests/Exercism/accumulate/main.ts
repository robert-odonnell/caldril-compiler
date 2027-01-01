import { accumulate } from './accumulate.ts'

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

function equalStringRows(actual: readonly (readonly string[])[], expected: readonly (readonly string[])[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} rows, got ${actual.length}`)
  }
  for (let row = 0; row < expected.length; row++) {
    const values = actual.at(row)
    if (values === undefined) throw new Error(`missing row ${row}`)
    equalStrings(values, expected[row])
  }
}

runCase("accumulate() > accumulation empty", () => {
  const accumulator = (e: number): number => e * e
  equalNumbers(accumulate([], accumulator), [])
})

runCase("accumulate() > accumulate squares", () => {
  const accumulator = (n: number): number => n * n
  const result = accumulate([1, 2, 3], accumulator)
  equalNumbers(result, [1, 4, 9])
})

runCase("accumulate() > accumulate upcases", () => {
  const accumulator = (word: string): string => word.toUpperCase()
  const result = accumulate('hello world'.split(/\s/), accumulator)
  equalStrings(result, ['HELLO', 'WORLD'])
})

runCase("accumulate() > accumulate reversed strings", () => {
  const accumulator = (word: string): string =>
    word.split('').reverse().join('')
  const result = accumulate(
    'the quick brown fox etc'.split(/\s/),
    accumulator
  )
  equalStrings(result, ['eht', 'kciuq', 'nworb', 'xof', 'cte'])
})

runCase("accumulate() > accumulate recursively", () => {
  const result = accumulate('a b c'.split(/\s/), (char: string) =>
    accumulate('1 2 3'.split(/\s/), (digit: string) => char + digit)
  )

  equalStringRows(result, [
    ['a1', 'a2', 'a3'],
    ['b1', 'b2', 'b3'],
    ['c1', 'c2', 'c3'],
  ])
})

console.log(`${passed} passed, ${failed} failed`)
