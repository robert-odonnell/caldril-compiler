import { Allergies } from './allergies.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

runCase("allergicTo > no allergies means not allergic", () => {
  const allergies = new Allergies(0)

  equalBoolean(allergies.allergicTo('peanuts'), false)
  equalBoolean(allergies.allergicTo('cats'), false)
  equalBoolean(allergies.allergicTo('strawberries'), false)
})

runCase("allergicTo > is allergic to eggs", () => {
  const allergies = new Allergies(1)

  equalBoolean(allergies.allergicTo('eggs'), true)
})

runCase("allergicTo > allergic to eggs in addition to other stuff", () => {
  const allergies = new Allergies(5)

  equalBoolean(allergies.allergicTo('eggs'), true)
  equalBoolean(allergies.allergicTo('shellfish'), true)
  equalBoolean(allergies.allergicTo('strawberries'), false)
})

runCase("list > no allergies at all", () => {
  const allergies = new Allergies(0)
  const expected: string[] = []

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to just eggs", () => {
  const allergies = new Allergies(1)
  const expected = ['eggs']

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to just peanuts", () => {
  const allergies = new Allergies(2)
  const expected = ['peanuts']

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to just strawberries", () => {
  const allergies = new Allergies(8)
  const expected = ['strawberries']

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to eggs and peanuts", () => {
  const allergies = new Allergies(3)
  const expected = ['eggs', 'peanuts']

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to more than eggs but not peanuts", () => {
  const allergies = new Allergies(5)
  const expected = ['eggs', 'shellfish']

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to lots of stuff", () => {
  const allergies = new Allergies(248)
  const expected = ['strawberries', 'tomatoes', 'chocolate', 'pollen', 'cats']

  equalStrings(allergies.list(), expected)
})

runCase("list > allergic to everything", () => {
  const allergies = new Allergies(255)
  const expected = [
    'eggs',
    'peanuts',
    'shellfish',
    'strawberries',
    'tomatoes',
    'chocolate',
    'pollen',
    'cats',
  ]

  equalStrings(allergies.list(), expected)
})

runCase("list > ignore non allergen score parts", () => {
  const allergies = new Allergies(509)
  const expected = [
    'eggs',
    'shellfish',
    'strawberries',
    'tomatoes',
    'chocolate',
    'pollen',
    'cats',
  ]

  equalStrings(allergies.list(), expected)
})

runCase("list > ignore non allergen score parts, without highest valid score", () => {
  const allergies = new Allergies(257)
  const expected = ['eggs']

  equalStrings(allergies.list(), expected)
})

console.log(`${passed} passed, ${failed} failed`)
