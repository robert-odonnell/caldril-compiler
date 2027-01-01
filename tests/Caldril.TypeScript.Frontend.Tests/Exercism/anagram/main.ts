import { Anagram } from './anagram.ts'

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

function checkMatches(actual: string[], expected: string[]): void {
  const found = new Set<string>(actual)
  const wanted = new Set<string>(expected)
  equalNumber(found.size, wanted.size)
  for (const word of wanted) {
    if (!found.has(word)) throw new Error(`missing match ${word}`)
  }
}

runCase("Anagram > no matches", () => {
  const subject = new Anagram('diaper')
  const matches = subject.matches('hello', 'world', 'zombies', 'pants')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > detects two anagrams", () => {
  const subject = new Anagram('solemn')
  const matches = subject.matches('lemons', 'cherry', 'melons')
  const expected = ['lemons', 'melons']

  checkMatches(matches, expected)
})

runCase("Anagram > does not detect anagram subsets", () => {
  const subject = new Anagram('good')
  const matches = subject.matches('dog', 'goody')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > detects anagram", () => {
  const subject = new Anagram('listen')
  const matches = subject.matches('enlists', 'google', 'inlets', 'banana')
  const expected = ['inlets']

  checkMatches(matches, expected)
})

runCase("Anagram > detects three anagrams", () => {
  const subject = new Anagram('allergy')
  const matches = subject.matches(
    'gallery',
    'ballerina',
    'regally',
    'clergy',
    'largely',
    'leading'
  )
  const expected = ['gallery', 'regally', 'largely']

  checkMatches(matches, expected)
})

runCase("Anagram > detects multiple anagrams with different case", () => {
  const subject = new Anagram('nose')
  const matches = subject.matches('Eons', 'ONES')
  const expected = ['Eons', 'ONES']

  checkMatches(matches, expected)
})

runCase("Anagram > does not detect non-anagrams with identical checksum", () => {
  const subject = new Anagram('mass')
  const matches = subject.matches('last')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > detects anagrams case-insensitively", () => {
  const subject = new Anagram('Orchestra')
  const matches = subject.matches('cashregister', 'Carthorse', 'radishes')
  const expected = ['Carthorse']

  checkMatches(matches, expected)
})

runCase("Anagram > detects anagrams using case-insensitive subject", () => {
  const subject = new Anagram('Orchestra')
  const matches = subject.matches('cashregister', 'carthorse', 'radishes')
  const expected = ['carthorse']

  checkMatches(matches, expected)
})

runCase("Anagram > detects anagrams using case-insensitive possible matches", () => {
  const subject = new Anagram('orchestra')
  const matches = subject.matches('cashregister', 'Carthorse', 'radishes')
  const expected = ['Carthorse']

  checkMatches(matches, expected)
})

runCase("Anagram > does not detect an anagram if the original word is repeated", () => {
  const subject = new Anagram('go')
  const matches = subject.matches('goGoGO')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > anagrams must use all letters exactly once", () => {
  const subject = new Anagram('tapper')
  const matches = subject.matches('patter')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > words are not anagrams of themselves", () => {
  const subject = new Anagram('BANANA')
  const matches = subject.matches('BANANA')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > words are not anagrams of themselves even if letter case is partially different", () => {
  const subject = new Anagram('BANANA')
  const matches = subject.matches('Banana')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > words are not anagrams of themselves even if letter case is completely different", () => {
  const subject = new Anagram('BANANA')
  const matches = subject.matches('Banana')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > words other than themselves can be anagrams", () => {
  const subject = new Anagram('LISTEN')
  const matches = subject.matches('LISTEN', 'Silent')
  const expected = ['Silent']

  checkMatches(matches, expected)
})

runCase("Anagram > handles case of greek letters", () => {
  const subject = new Anagram('ΑΒΓ')
  const matches = subject.matches('ΒΓΑ', 'ΒΓΔ', 'γβα', 'αβγ')
  const expected = ['ΒΓΑ', 'γβα']

  checkMatches(matches, expected)
})

runCase("Anagram > different characters may have the same bytes", () => {
  const subject = new Anagram('a⬂')
  const matches = subject.matches('€a')
  const expected: string[] = []

  checkMatches(matches, expected)
})

runCase("Anagram > matches() accepts string arguments", () => {
  const subject = new Anagram('ant')
  const matches = subject.matches('stand', 'tan', 'at')
  const expected = ['tan']

  checkMatches(matches, expected)
})

runCase("Anagram > matches() accepts single string argument", () => {
  const subject = new Anagram('ant')
  const matches = subject.matches('tan')
  const expected = ['tan']

  checkMatches(matches, expected)
})

console.log(`${passed} passed, ${failed} failed`)
