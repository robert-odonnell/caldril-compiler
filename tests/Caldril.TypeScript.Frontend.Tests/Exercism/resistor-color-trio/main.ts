import { decodedResistorValue } from './resistor-color-trio.ts'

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

runCase("Resistor Colors > Orange and orange and black", () => {
  equalString(decodedResistorValue(['orange', 'orange', 'black']), '33 ohms')
})

runCase("Resistor Colors > Blue and grey and brown", () => {
  equalString(decodedResistorValue(['blue', 'grey', 'brown']), '680 ohms')
})

runCase("Resistor Colors > Red and black and red", () => {
  equalString(decodedResistorValue(['red', 'black', 'red']), '2 kiloohms')
})

runCase("Resistor Colors > Green and brown and orange", () => {
  equalString(decodedResistorValue(['green', 'brown', 'orange']), '51 kiloohms')
})

runCase("Resistor Colors > Yellow and violet and yellow", () => {
  equalString(decodedResistorValue(['yellow', 'violet', 'yellow']), '470 kiloohms')
})

runCase("Resistor Colors > Blue and violet and blue", () => {
  equalString(decodedResistorValue(['blue', 'violet', 'blue']), '67 megaohms')
})

runCase("Resistor Colors > Minimum possible value", () => {
  equalString(decodedResistorValue(['black', 'black', 'black']), '0 ohms')
})

runCase("Resistor Colors > Maximum possible value", () => {
  equalString(decodedResistorValue(['white', 'white', 'white']), '99 gigaohms')
})

runCase("Resistor Colors > First two colors make an invalid octal number", () => {
  equalString(decodedResistorValue(['black', 'grey', 'black']), '8 ohms')
})

runCase("Resistor Colors > Ignore extra colors", () => {
  equalString(decodedResistorValue(['blue', 'green', 'yellow', 'orange']), '650 kiloohms')
})

console.log(`${passed} passed, ${failed} failed`)
