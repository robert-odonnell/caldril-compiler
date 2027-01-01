import { isPaired } from './matching-brackets.ts'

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

runCase("Matching Brackets > paired square brackets", () => {
  equalBoolean(isPaired('[]'), true)
})

runCase("Matching Brackets > empty string", () => {
  equalBoolean(isPaired(''), true)
})

runCase("Matching Brackets > unpaired brackets", () => {
  equalBoolean(isPaired('[['), false)
})

runCase("Matching Brackets > wrong ordered brackets", () => {
  equalBoolean(isPaired('}{'), false)
})

runCase("Matching Brackets > wrong closing bracket", () => {
  equalBoolean(isPaired('{]'), false)
})

runCase("Matching Brackets > paired with whitespace", () => {
  equalBoolean(isPaired('{ }'), true)
})

runCase("Matching Brackets > partially paired brackets", () => {
  equalBoolean(isPaired('{[])'), false)
})

runCase("Matching Brackets > simple nested brackets", () => {
  equalBoolean(isPaired('{[]}'), true)
})

runCase("Matching Brackets > several paired brackets", () => {
  equalBoolean(isPaired('{}[]'), true)
})

runCase("Matching Brackets > paired and nested brackets", () => {
  equalBoolean(isPaired('([{}({}[])])'), true)
})

runCase("Matching Brackets > unopened closing brackets", () => {
  equalBoolean(isPaired('{[)][]}'), false)
})

runCase("Matching Brackets > unpaired and nested brackets", () => {
  equalBoolean(isPaired('([{])'), false)
})

runCase("Matching Brackets > paired and wrong nested brackets", () => {
  equalBoolean(isPaired('[({]})'), false)
})

runCase("Matching Brackets > paired and wrong nested brackets but innermost are correct", () => {
  equalBoolean(isPaired('[({}])'), false)
})

runCase("Matching Brackets > paired and incomplete brackets", () => {
  equalBoolean(isPaired('{}['), false)
})

runCase("Matching Brackets > too many closing brackets", () => {
  equalBoolean(isPaired('[]]'), false)
})

runCase("Matching Brackets > early unexpected brackets", () => {
  equalBoolean(isPaired(')()'), false)
})

runCase("Matching Brackets > early mismatched brackets", () => {
  equalBoolean(isPaired('{)()'), false)
})

runCase("Matching Brackets > math expression", () => {
  equalBoolean(isPaired('(((185 + 223.85) * 15) - 543)/2'), true)
})

runCase("Matching Brackets > complex latex expression", () => {
  equalBoolean(isPaired(
      '\\left(\\begin{array}{cc} \\frac{1}{3} & x\\\\ \\mathrm{e}^{x} &... x^2 \\end{array}\\right)'
    ), true)
})

console.log(`${passed} passed, ${failed} failed`)
