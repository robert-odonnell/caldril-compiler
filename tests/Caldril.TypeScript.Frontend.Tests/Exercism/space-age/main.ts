import { age } from './space-age.ts'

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

runCase("Space Age > age on Earth", () => {
  equalNumber(age('earth', 1000000000), 31.69)
})

runCase("Space Age > age on Mercury", () => {
  equalNumber(age('mercury', 2134835688), 280.88)
})

runCase("Space Age > age on Venus", () => {
  equalNumber(age('venus', 189839836), 9.78)
})

runCase("Space Age > age on Mars", () => {
  equalNumber(age('mars', 2129871239), 35.88)
})

runCase("Space Age > age on Jupiter", () => {
  equalNumber(age('jupiter', 901876382), 2.41)
})

runCase("Space Age > age on Saturn", () => {
  equalNumber(age('saturn', 2000000000), 2.15)
})

runCase("Space Age > age on Uranus", () => {
  equalNumber(age('uranus', 1210123456), 0.46)
})

runCase("Space Age > age on Neptune", () => {
  equalNumber(age('neptune', 1821023456), 0.35)
})

console.log(`${passed} passed, ${failed} failed`)
