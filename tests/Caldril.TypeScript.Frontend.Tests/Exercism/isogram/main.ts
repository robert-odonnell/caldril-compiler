import { isIsogram } from './isogram.ts'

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

runCase("Check if the given string is an isogram > empty string", () => {
  const expected = true
  equalBoolean(isIsogram(''), expected)
})

runCase("Check if the given string is an isogram > isogram with only lower case characters", () => {
  const expected = true
  equalBoolean(isIsogram('isogram'), expected)
})

runCase("Check if the given string is an isogram > word with one duplicated character", () => {
  const expected = false
  equalBoolean(isIsogram('eleven'), expected)
})

runCase("Check if the given string is an isogram > word with one duplicated character from the end of the alphabet", () => {
  const expected = false
  equalBoolean(isIsogram('zzyzx'), expected)
})

runCase("Check if the given string is an isogram > longest reported english isogram", () => {
  const expected = true
  equalBoolean(isIsogram('subdermatoglyphic'), expected)
})

runCase("Check if the given string is an isogram > word with duplicated character in mixed case", () => {
  const expected = false
  equalBoolean(isIsogram('Alphabet'), expected)
})

runCase("Check if the given string is an isogram > word with duplicated character in mixed case, lowercase first", () => {
  const expected = false
  equalBoolean(isIsogram('alphAbet'), expected)
})

runCase("Check if the given string is an isogram > hypothetical isogrammic word with hyphen", () => {
  const expected = true
  equalBoolean(isIsogram('thumbscrew-japingly'), expected)
})

runCase("Check if the given string is an isogram > hypothetical word with duplicated character following hyphen", () => {
  const expected = false
  equalBoolean(isIsogram('thumbscrew-jappingly'), expected)
})

runCase("Check if the given string is an isogram > isogram with duplicated hyphen", () => {
  const expected = true
  equalBoolean(isIsogram('six-year-old'), expected)
})

runCase("Check if the given string is an isogram > made-up name that is an isogram", () => {
  const expected = true
  equalBoolean(isIsogram('Emily Jung Schwartzkopf'), expected)
})

runCase("Check if the given string is an isogram > duplicated character in the middle", () => {
  const expected = false
  equalBoolean(isIsogram('accentor'), expected)
})

runCase("Check if the given string is an isogram > same first and last characters", () => {
  const expected = false
  equalBoolean(isIsogram('angola'), expected)
})

runCase("Check if the given string is an isogram > word with duplicated character and with two hyphens", () => {
  const expected = false
  equalBoolean(isIsogram('up-to-date'), expected)
})

console.log(`${passed} passed, ${failed} failed`)
