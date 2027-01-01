import { decodedValue } from './resistor-color-duo.ts'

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

runCase("Resistor Colors > Brown and black", () => {
  equalNumber(decodedValue(['brown', 'black']), 10)
})

runCase("Resistor Colors > Blue and grey", () => {
  equalNumber(decodedValue(['blue', 'grey']), 68)
})

runCase("Resistor Colors > White and red", () => {
  equalNumber(decodedValue(['white', 'red']), 92)
})

runCase("Resistor Colors > Yellow and violet", () => {
  equalNumber(decodedValue(['yellow', 'violet']), 47)
})

runCase("Resistor Colors > Orange and orange", () => {
  equalNumber(decodedValue(['orange', 'orange']), 33)
})

runCase("Resistor Colors > Ignore additional colors", () => {
  equalNumber(decodedValue(['green', 'brown', 'orange']), 51)
})

runCase("Resistor Colors > Black and brown, one-digit", () => {
  equalNumber(decodedValue(['black', 'brown']), 1)
})

console.log(`${passed} passed, ${failed} failed`)
