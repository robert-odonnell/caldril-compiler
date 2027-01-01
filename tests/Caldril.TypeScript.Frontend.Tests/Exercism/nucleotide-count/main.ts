import { nucleotideCounts } from './nucleotide-count.ts'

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

type Counts = { A: number; C: number; G: number; T: number }
function equalCounts(actual: Counts, expected: Counts): void {
  equalNumbers([actual.A, actual.C, actual.G, actual.T], [expected.A, expected.C, expected.G, expected.T])
}

runCase("count all nucleotides in a strand > empty strand", () => {
  const expected = {
    A: 0,
    C: 0,
    G: 0,
    T: 0,
  }
  equalCounts(nucleotideCounts(''), expected)
})

runCase("count all nucleotides in a strand > can count one nucleotide in single-character input", () => {
  const expected = {
    A: 0,
    C: 0,
    G: 1,
    T: 0,
  }
  equalCounts(nucleotideCounts('G'), expected)
})

runCase("count all nucleotides in a strand > strand with repeated nucleotide", () => {
  const expected = {
    A: 0,
    C: 0,
    G: 7,
    T: 0,
  }
  equalCounts(nucleotideCounts('GGGGGGG'), expected)
})

runCase("count all nucleotides in a strand > strand with multiple nucleotides", () => {
  const expected = {
    A: 20,
    C: 12,
    G: 17,
    T: 21,
  }
  equalCounts(nucleotideCounts(
      'AGCTTTTCATTCTGACTGCAACGGGCAATATGTCTCTGTGTGGATTAAAAAAAGAGTGTCTGATAGCAGC'
    ), expected)
})

runCase("count all nucleotides in a strand > strand with invalid nucleotides", () => {
  const expected = 'Invalid nucleotide in strand'
  throwsMessage(() => {
    nucleotideCounts('AGXXACT')
  }, expected, false)
})

console.log(`${passed} passed, ${failed} failed`)
