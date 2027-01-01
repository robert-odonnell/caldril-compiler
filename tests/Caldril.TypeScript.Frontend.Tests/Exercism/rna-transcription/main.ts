import { toRna } from './rna-transcription.ts'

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

function equalString(actual: string | undefined, expected: string | undefined): void {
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

runCase("Transcriptor > transcribes cytosine to guanine", () => {
  equalString(toRna('C'), 'G')
})

runCase("Transcriptor > transcribes guanine to cytosine", () => {
  equalString(toRna('G'), 'C')
})

runCase("Transcriptor > transcribes adenine to uracil", () => {
  equalString(toRna('A'), 'U')
})

runCase("Transcriptor > transcribes thymine to adenine", () => {
  equalString(toRna('T'), 'A')
})

runCase("Transcriptor > transcribes all dna nucleotides to their rna complements", () => {
  equalString(toRna('ACGTGGTCTTAA'), 'UGCACCAGAAUU')
})

runCase("Transcriptor > correctly handles invalid input", () => {
  throwsMessage(() => { toRna('U') }, 'Invalid input DNA.', false)
})

runCase("Transcriptor > correctly handles completely invalid input", () => {
  throwsMessage(() => { toRna('XXX') }, 'Invalid input DNA.', false)
})

runCase("Transcriptor > correctly handles partially invalid input", () => {
  throwsMessage(() => { toRna('ACGTXXXCTTAA') }, 'Invalid input DNA.', false)
})

console.log(`${passed} passed, ${failed} failed`)
