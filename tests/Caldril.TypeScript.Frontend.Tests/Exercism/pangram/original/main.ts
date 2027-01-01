import { isPangram } from './pangram.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Pangram() > empty sentence", () => {
  equalBoolean(isPangram(''), false)
})

runCase("Pangram() > perfect lower case", () => {
  equalBoolean(isPangram('abcdefghijklmnopqrstuvwxyz'), true)
})

runCase("Pangram() > only lower case", () => {
  equalBoolean(isPangram('the quick brown fox jumps over the lazy dog'), true)
})

runCase("Pangram() > missing the letter 'x'", () => {
  equalBoolean(isPangram('a quick movement of the enemy will jeopardize five gunboats'), false)
})

runCase("Pangram() > missing the letter 'h'", () => {
  equalBoolean(isPangram('five boxing wizards jump quickly at it'), false)
})

runCase("Pangram() > with underscores", () => {
  equalBoolean(isPangram('the_quick_brown_fox_jumps_over_the_lazy_dog'), true)
})

runCase("Pangram() > with numbers", () => {
  equalBoolean(isPangram('the 1 quick brown fox jumps over the 2 lazy dogs'), true)
})

runCase("Pangram() > missing letters replaced by numbers", () => {
  equalBoolean(isPangram('7h3 qu1ck brown fox jumps ov3r 7h3 lazy dog'), false)
})

runCase("Pangram() > mixed case and punctuation", () => {
  equalBoolean(isPangram('"Five quacking Zephyrs jolt my wax bed."'), true)
})

runCase("Pangram() > a-m and A-M are 26 different characters but not a pangram", () => {
  equalBoolean(isPangram('abcdefghijklm ABCDEFGHIJKLM'), false)
})

console.log(`${passed} passed, ${failed} failed`)
