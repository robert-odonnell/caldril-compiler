import { count } from './word-count.ts'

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

function equalCounts(actual: Map<string, number>, expected: Map<string, number>): void {
  if (actual.size !== expected.size) throw new Error(`expected ${expected.size} distinct words, got ${actual.size}`)
  for (const [word, count] of expected) {
    const result = actual.get(word)
    if (result !== count) throw new Error(`for ${word}, expected ${count}, got ${result}`)
  }
}

runCase("count() > counts one word", () => {
  const expectedCounts = new Map<string, number>([["word", 1]])
  equalCounts(count('word'), expectedCounts)
})

runCase("count() > counts one of each", () => {
  const expectedCounts = new Map<string, number>([["one", 1], ["of", 1], ["each", 1]])
  equalCounts(count('one of each'), expectedCounts)
})

runCase("count() > counts multiple occurrences", () => {
  const expectedCounts = new Map<string, number>([["one", 1], ["fish", 4], ["two", 1], ["red", 1], ["blue", 1]])
  equalCounts(count('one fish two fish red fish blue fish'), expectedCounts)
})

runCase("count() > handles cramped lists", () => {
  const expectedCounts = new Map<string, number>([["one", 1], ["two", 1], ["three", 1]])
  equalCounts(count('one,two,three'), expectedCounts)
})

runCase("count() > handles expanded lists", () => {
  const expectedCounts = new Map<string, number>([["one", 1], ["two", 1], ["three", 1]])
  equalCounts(count('one,\ntwo,\nthree'), expectedCounts)
})

runCase("count() > ignores punctuation", () => {
  const expectedCounts = new Map<string, number>([["car", 1], ["carpet", 1], ["as", 1], ["java", 1], ["javascript", 1]])
  equalCounts(count('car: carpet as java: javascript!!&@$%^&"'), expectedCounts)
})

runCase("count() > includes numbers", () => {
  const expectedCounts = new Map<string, number>([["testing", 2], ["1", 1], ["2", 1]])
  equalCounts(count('testing, 1, 2 testing'), expectedCounts)
})

runCase("count() > normalizes case", () => {
  const expectedCounts = new Map<string, number>([["go", 3], ["stop", 2]])
  equalCounts(count('go Go GO Stop stop'), expectedCounts)
})

runCase("count() > with apostrophes", () => {
  const expectedCounts = new Map<string, number>([["first", 1], ["don't", 2], ["laugh", 1], ["then", 1], ["cry", 1], ["you're", 1], ["getting", 1], ["it", 1]])
  equalCounts(count("'First: don't laugh. Then: don't cry. You're getting it.'"), expectedCounts)
})

runCase("count() > substrings from the beginning", () => {
  const expectedCounts = new Map<string, number>([["joe", 1], ["can't", 1], ["tell", 1], ["between", 1], ["app", 1], ["apple", 1], ["and", 1], ["a", 1]])
  equalCounts(count("Joe can't tell between app, apple and a."), expectedCounts)
})

runCase("count() > multiple spaces not detected as a word", () => {
  const expectedCounts = new Map<string, number>([["multiple", 1], ["whitespaces", 1]])
  equalCounts(count(' multiple   whitespaces'), expectedCounts)
})

runCase("count() > alternating word separators not detected as a word", () => {
  const expectedCounts = new Map<string, number>([["one", 1], ["two", 1], ["three", 1]])
  equalCounts(count(",\n,one,\n ,two \n 'three'"), expectedCounts)
})

runCase("count() > quotation for word with apostrophe", () => {
  const expectedCounts = new Map<string, number>([["can", 1], ["can't", 2]])
  equalCounts(count("can, can't, 'can't'"), expectedCounts)
})

runCase("count() > handles properties that exist on Object’s prototype", () => {
  const expectedCounts = new Map<string, number>([["reserved", 1], ["words", 1], ["like", 1], ["constructor", 1], ["and", 1], ["tostring", 1], ["ok", 1]])
  equalCounts(count('reserved words like constructor and toString ok?'), expectedCounts)
})

console.log(`${passed} passed, ${failed} failed`)
