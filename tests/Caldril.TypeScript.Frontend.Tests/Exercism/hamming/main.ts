import { compute } from './hamming.ts'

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

runCase("Hamming > empty strands", () => {
  equalNumber(compute('', ''), 0)
})

runCase("Hamming > single letter identical strands", () => {
  equalNumber(compute('A', 'A'), 0)
})

runCase("Hamming > single letter different strands", () => {
  equalNumber(compute('G', 'T'), 1)
})

runCase("Hamming > long identical strands", () => {
  equalNumber(compute('GGACTGAAATCTG', 'GGACTGAAATCTG'), 0)
})

runCase("Hamming > long different strands", () => {
  equalNumber(compute('GGACGGATTCTG', 'AGGACGGATTCT'), 9)
})

runCase("Hamming > disallow first strand longer", () => {
  throwsMessage(() => {
    compute('AATG', 'AAA')
  }, 'DNA strands must be of equal length.', false)
})

runCase("Hamming > disallow second strand longer", () => {
  throwsMessage(() => {
    compute('ATA', 'AGTG')
  }, 'DNA strands must be of equal length.', false)
})

runCase("Hamming > disallow empty first strand", () => {
  throwsMessage(() => {
    compute('', 'G')
  }, 'DNA strands must be of equal length.', false)
})

runCase("Hamming > disallow empty second strand", () => {
  throwsMessage(() => {
    compute('G', '')
  }, 'DNA strands must be of equal length.', false)
})

console.log(`${passed} passed, ${failed} failed`)
