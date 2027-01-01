import { score } from './scrabble-score.ts'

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

runCase("Scrabble > scores an empty word as zero", () => {
  equalNumber(score(''), 0)
})

runCase("Scrabble > scores a null as zero", () => {
  equalNumber(score(undefined), 0)
})

runCase("Scrabble > scores a very short word", () => {
  equalNumber(score('a'), 1)
})

runCase("Scrabble > scores the word by the number of letters", () => {
  equalNumber(score('street'), 6)
})

runCase("Scrabble > scores more complicated words with more", () => {
  equalNumber(score('quirky'), 22)
})

runCase("Scrabble > scores case insensitive words", () => {
  equalNumber(score('OXYPHENBUTAZONE'), 41)
})

console.log(`${passed} passed, ${failed} failed`)
