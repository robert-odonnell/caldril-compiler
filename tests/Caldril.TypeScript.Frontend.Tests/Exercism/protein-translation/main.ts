import { translate } from './protein-translation.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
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

runCase("Translate input RNA sequences into proteins > Methionine RNA sequence", () => {
  const expected = ['Methionine']
  equalStrings(translate('AUG'), expected)
})

runCase("Translate input RNA sequences into proteins > Phenylalanine RNA sequence 1", () => {
  const expected = ['Phenylalanine']
  equalStrings(translate('UUU'), expected)
})

runCase("Translate input RNA sequences into proteins > Phenylalanine RNA sequence 2", () => {
  const expected = ['Phenylalanine']
  equalStrings(translate('UUC'), expected)
})

runCase("Translate input RNA sequences into proteins > Leucine RNA sequence 1", () => {
  const expected = ['Leucine']
  equalStrings(translate('UUA'), expected)
})

runCase("Translate input RNA sequences into proteins > Leucine RNA sequence 2", () => {
  const expected = ['Leucine']
  equalStrings(translate('UUG'), expected)
})

runCase("Translate input RNA sequences into proteins > Serine RNA sequence 1", () => {
  const expected = ['Serine']
  equalStrings(translate('UCU'), expected)
})

runCase("Translate input RNA sequences into proteins > Serine RNA sequence 2", () => {
  const expected = ['Serine']
  equalStrings(translate('UCC'), expected)
})

runCase("Translate input RNA sequences into proteins > Serine RNA sequence 3", () => {
  const expected = ['Serine']
  equalStrings(translate('UCA'), expected)
})

runCase("Translate input RNA sequences into proteins > Serine RNA sequence 4", () => {
  const expected = ['Serine']
  equalStrings(translate('UCG'), expected)
})

runCase("Translate input RNA sequences into proteins > Tyrosine RNA sequence 1", () => {
  const expected = ['Tyrosine']
  equalStrings(translate('UAU'), expected)
})

runCase("Translate input RNA sequences into proteins > Tyrosine RNA sequence 2", () => {
  const expected = ['Tyrosine']
  equalStrings(translate('UAC'), expected)
})

runCase("Translate input RNA sequences into proteins > Cysteine RNA sequence 1", () => {
  const expected = ['Cysteine']
  equalStrings(translate('UGU'), expected)
})

runCase("Translate input RNA sequences into proteins > Cysteine RNA sequence 2", () => {
  const expected = ['Cysteine']
  equalStrings(translate('UGC'), expected)
})

runCase("Translate input RNA sequences into proteins > Tryptophan RNA sequence", () => {
  const expected = ['Tryptophan']
  equalStrings(translate('UGG'), expected)
})

runCase("Translate input RNA sequences into proteins > STOP codon RNA sequence 1", () => {
  const expected: string[] = []
  equalStrings(translate('UAA'), expected)
})

runCase("Translate input RNA sequences into proteins > STOP codon RNA sequence 2", () => {
  const expected: string[] = []
  equalStrings(translate('UAG'), expected)
})

runCase("Translate input RNA sequences into proteins > STOP codon RNA sequence 3", () => {
  const expected: string[] = []
  equalStrings(translate('UGA'), expected)
})

runCase("Translate input RNA sequences into proteins > Sequence of two protein codons translates into proteins", () => {
  const expected = ['Phenylalanine', 'Phenylalanine']
  equalStrings(translate('UUUUUU'), expected)
})

runCase("Translate input RNA sequences into proteins > Sequence of two different protein codons translates into proteins", () => {
  const expected = ['Leucine', 'Leucine']
  equalStrings(translate('UUAUUG'), expected)
})

runCase("Translate input RNA sequences into proteins > Translate RNA strand into correct protein list", () => {
  const expected = ['Methionine', 'Phenylalanine', 'Tryptophan']
  equalStrings(translate('AUGUUUUGG'), expected)
})

runCase("Translate input RNA sequences into proteins > Translation stops if STOP codon at beginning of sequence", () => {
  const expected: string[] = []
  equalStrings(translate('UAGUGG'), expected)
})

runCase("Translate input RNA sequences into proteins > Translation stops if STOP codon at end of two-codon sequence", () => {
  const expected = ['Tryptophan']
  equalStrings(translate('UGGUAG'), expected)
})

runCase("Translate input RNA sequences into proteins > Translation stops if STOP codon at end of three-codon sequence", () => {
  const expected = ['Methionine', 'Phenylalanine']
  equalStrings(translate('AUGUUUUAA'), expected)
})

runCase("Translate input RNA sequences into proteins > Translation stops if STOP codon in middle of three-codon sequence", () => {
  const expected = ['Tryptophan']
  equalStrings(translate('UGGUAGUGG'), expected)
})

runCase("Translate input RNA sequences into proteins > Translation stops if STOP codon in middle of six-codon sequence", () => {
  const expected = ['Tryptophan', 'Cysteine', 'Tyrosine']
  equalStrings(translate('UGGUGUUAUUAAUGGUUU'), expected)
})

runCase("Translate input RNA sequences into proteins > Sequence of two non-STOP codons does not translate to a STOP codon", () => {
  const expected = ['Methionine', 'Methionine']
  equalStrings(translate('AUGAUG'), expected)
})

runCase("Translate input RNA sequences into proteins > Unknown amino acids, not part of a codon, can't translate", () => {
  throwsMessage(() => {
    translate('XYZ')
  }, 'Invalid codon', false)
})

runCase("Translate input RNA sequences into proteins > Incomplete RNA sequence can't translate", () => {
  throwsMessage(() => {
    translate('AUGU')
  }, 'Invalid codon', false)
})

runCase("Translate input RNA sequences into proteins > Incomplete RNA sequence can translate if valid until a STOP codon", () => {
  const expected = ['Phenylalanine', 'Phenylalanine']
  equalStrings(translate('UUCUUCUAAUGGU'), expected)
})

console.log(`${passed} passed, ${failed} failed`)
