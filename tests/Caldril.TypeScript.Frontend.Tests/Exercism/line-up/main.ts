import { format } from './line-up.ts'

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

runCase("Line Up > format smallest non-exceptional ordinal numeral 4", () => {
  equalString(format('Gianna', 4), 'Gianna, you are the 4th customer we serve today. Thank you!')
})

runCase("Line Up > format greatest single digit non-exceptional ordinal numeral 9", () => {
  equalString(format('Maarten', 9), 'Maarten, you are the 9th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 5", () => {
  equalString(format('Petronila', 5), 'Petronila, you are the 5th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 6", () => {
  equalString(format('Attakullakulla', 6), 'Attakullakulla, you are the 6th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 7", () => {
  equalString(format('Kate', 7), 'Kate, you are the 7th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 8", () => {
  equalString(format('Maximiliano', 8), 'Maximiliano, you are the 8th customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 1", () => {
  equalString(format('Mary', 1), 'Mary, you are the 1st customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 2", () => {
  equalString(format('Haruto', 2), 'Haruto, you are the 2nd customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 3", () => {
  equalString(format('Henriette', 3), 'Henriette, you are the 3rd customer we serve today. Thank you!')
})

runCase("Line Up > format smallest two digit non-exceptional ordinal numeral 10", () => {
  equalString(format('Alvarez', 10), 'Alvarez, you are the 10th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 11", () => {
  equalString(format('Jacqueline', 11), 'Jacqueline, you are the 11th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 12", () => {
  equalString(format('Juan', 12), 'Juan, you are the 12th customer we serve today. Thank you!')
})

runCase("Line Up > format non-exceptional ordinal numeral 13", () => {
  equalString(format('Patricia', 13), 'Patricia, you are the 13th customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 21", () => {
  equalString(format('Washi', 21), 'Washi, you are the 21st customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 62", () => {
  equalString(format('Nayra', 62), 'Nayra, you are the 62nd customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 100", () => {
  equalString(format('John', 100), 'John, you are the 100th customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 101", () => {
  equalString(format('Zeinab', 101), 'Zeinab, you are the 101st customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 112", () => {
  equalString(format('Knud', 112), 'Knud, you are the 112th customer we serve today. Thank you!')
})

runCase("Line Up > format exceptional ordinal numeral 123", () => {
  equalString(format('Yma', 123), 'Yma, you are the 123rd customer we serve today. Thank you!')
})

console.log(`${passed} passed, ${failed} failed`)
