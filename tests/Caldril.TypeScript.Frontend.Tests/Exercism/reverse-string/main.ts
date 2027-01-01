import { reverse } from './reverse-string.ts'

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

runCase("Reverse String > an empty string", () => {
  const expected = ''
  equalString(reverse(''), expected)
})

runCase("Reverse String > a word", () => {
  const expected = 'tobor'
  equalString(reverse('robot'), expected)
})

runCase("Reverse String > a capitalized word", () => {
  const expected = 'nemaR'
  equalString(reverse('Ramen'), expected)
})

runCase("Reverse String > a sentence with punctuation", () => {
  const expected = `!yrgnuh m'I`
  equalString(reverse(`I'm hungry!`), expected)
})

runCase("Reverse String > a palindrome", () => {
  const expected = 'racecar'
  equalString(reverse('racecar'), expected)
})

runCase("Reverse String > an even-sized word", () => {
  const expected = 'reward'
  equalString(reverse('drawer'), expected)
})

runCase("Reverse String > wide characters", () => {
  const expected = '猫子'
  equalString(reverse('子猫'), expected)
})

console.log(`${passed} passed, ${failed} failed`)
