import { parse } from './acronym.ts'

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

runCase("Acronym are produced from > title cased phrases", () => {
  equalString(parse('Portable Network Graphics'), 'PNG')
})

runCase("Acronym are produced from > other title cased phrases", () => {
  equalString(parse('Ruby on Rails'), 'ROR')
})

runCase("Acronym are produced from > inconsistently cased phrases", () => {
  equalString(parse('HyperText Markup Language'), 'HTML')
})

runCase("Acronym are produced from > phrases with punctuation", () => {
  equalString(parse('First In, First Out'), 'FIFO')
})

runCase("Acronym are produced from > other phrases with punctuation", () => {
  equalString(parse('PHP: Hypertext Preprocessor'), 'PHP')
})

runCase("Acronym are produced from > phrases with punctuation and sentence casing", () => {
  equalString(parse('Complementary metal-oxide semiconductor'), 'CMOS')
})

console.log(`${passed} passed, ${failed} failed`)
