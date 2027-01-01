import { translate } from './pig-latin.ts'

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

runCase("ay is added to words that start with vowels > word beginning with a", () => {
  const expected = 'appleay'
  equalString(translate('apple'), expected)
})

runCase("ay is added to words that start with vowels > word beginning with e", () => {
  const expected = 'earay'
  equalString(translate('ear'), expected)
})

runCase("ay is added to words that start with vowels > word beginning with i", () => {
  const expected = 'iglooay'
  equalString(translate('igloo'), expected)
})

runCase("ay is added to words that start with vowels > word beginning with o", () => {
  const expected = 'objectay'
  equalString(translate('object'), expected)
})

runCase("ay is added to words that start with vowels > word beginning with u", () => {
  const expected = 'underay'
  equalString(translate('under'), expected)
})

runCase("ay is added to words that start with vowels > word beginning with a vowel and followed by a qu", () => {
  const expected = 'equalay'
  equalString(translate('equal'), expected)
})

runCase("first letter and ay are moved to the end of words that start with consonants > word beginning with p", () => {
  const expected = 'igpay'
  equalString(translate('pig'), expected)
})

runCase("first letter and ay are moved to the end of words that start with consonants > word beginning with k", () => {
  const expected = 'oalakay'
  equalString(translate('koala'), expected)
})

runCase("first letter and ay are moved to the end of words that start with consonants > word beginning with x", () => {
  const expected = 'enonxay'
  equalString(translate('xenon'), expected)
})

runCase("first letter and ay are moved to the end of words that start with consonants > word beginning with q without a following u", () => {
  const expected = 'atqay'
  equalString(translate('qat'), expected)
})

runCase("first letter and ay are moved to the end of words that start with consonants > word beginning with consonant and vowel containing qu", () => {
  const expected = 'iquidlay'
  equalString(translate('liquid'), expected)
})

runCase("some letter clusters are treated like a single consonant > word beginning with ch", () => {
  const expected = 'airchay'
  equalString(translate('chair'), expected)
})

runCase("some letter clusters are treated like a single consonant > word beginning with qu", () => {
  const expected = 'eenquay'
  equalString(translate('queen'), expected)
})

runCase("some letter clusters are treated like a single consonant > word beginning with qu and a preceding consonant", () => {
  const expected = 'aresquay'
  equalString(translate('square'), expected)
})

runCase("some letter clusters are treated like a single consonant > word beginning with th", () => {
  const expected = 'erapythay'
  equalString(translate('therapy'), expected)
})

runCase("some letter clusters are treated like a single consonant > word beginning with thr", () => {
  const expected = 'ushthray'
  equalString(translate('thrush'), expected)
})

runCase("some letter clusters are treated like a single consonant > word beginning with sch", () => {
  const expected = 'oolschay'
  equalString(translate('school'), expected)
})

runCase("position of y in a word determines if it is a consonant or a vowel > y is treated like a consonant at the beginning of a word", () => {
  const expected = 'ellowyay'
  equalString(translate('yellow'), expected)
})

runCase("position of y in a word determines if it is a consonant or a vowel > y as second letter in two letter word", () => {
  const expected = 'ymay'
  equalString(translate('my'), expected)
})

runCase("phrases are translated > a whole phrase", () => {
  const expected = 'ickquay astfay unray'
  equalString(translate('quick fast run'), expected)
})

console.log(`${passed} passed, ${failed} failed`)
